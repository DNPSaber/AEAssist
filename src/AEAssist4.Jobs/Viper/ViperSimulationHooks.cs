using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Viper.ViperActions;
using static AEAssist4.Jobs.Viper.ViperGaugeModel;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist4.Jobs.Viper;

/// <summary>结算蝰蛇剑士动态连击、锐牙强化、双刃连击、飞蛇之魂、祖灵降临与蛇尾/双牙追击。</summary>
internal sealed class ViperSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint id, ISimulatedWorldView world)
    {
        var dread = (ViperDreadCombo)Read(world, DreadComboSlot);
        var serpent = (ViperSerpentCombo)Read(world, SerpentComboSlot);
        var reawakened = world.HasPlayerStatus(ReawakenedStatus);
        var tribute = Read(world, AnguineTributeSlot);
        var maxTribute = world.PlayerLevel >= OuroborosLevel ? AnguineTributeCap : BaseAnguineTributeCap;

        if (id == HuntersSting.CanonicalId || id == SwiftskinsSting.CanonicalId)
            return world.LastComboActionId == SteelFangs.CanonicalId || world.LastComboActionId == ReavingFangs.CanonicalId;

        if (id == HuntersBite.CanonicalId || id == SwiftskinsBite.CanonicalId)
            return world.LastComboActionId == SteelMaw.CanonicalId || world.LastComboActionId == ReavingMaw.CanonicalId;

        if (id == JaggedMaw.CanonicalId || id == BloodiedMaw.CanonicalId)
            return world.LastComboActionId == HuntersBite.CanonicalId || world.LastComboActionId == SwiftskinsBite.CanonicalId;

        if (id == HuntersCoil.CanonicalId)
            return dread is ViperDreadCombo.Dreadwinder or ViperDreadCombo.SwiftskinsCoil;

        if (id == SwiftskinsCoil.CanonicalId)
            return dread is ViperDreadCombo.Dreadwinder or ViperDreadCombo.HuntersCoil;

        if (id == HuntersDen.CanonicalId)
            return dread is ViperDreadCombo.PitOfDread or ViperDreadCombo.SwiftskinsDen;

        if (id == SwiftskinsDen.CanonicalId)
            return dread is ViperDreadCombo.PitOfDread or ViperDreadCombo.HuntersDen;

        if (id == Reawaken.CanonicalId)
            return !reawakened
                && (world.HasPlayerStatus(ReadyToReawakenStatus) || Read(world, SerpentOfferingSlot) >= ReawakenCost);

        if (id == FirstGeneration.CanonicalId)
            return reawakened && tribute == maxTribute;

        if (id == SecondGeneration.CanonicalId)
            return reawakened && tribute == maxTribute - 1;

        if (id == ThirdGeneration.CanonicalId)
            return reawakened && tribute == maxTribute - 2;

        if (id == FourthGeneration.CanonicalId)
            return reawakened && tribute == maxTribute - 3;

        if (id == Ouroboros.CanonicalId)
            return reawakened && tribute == 1 && world.PlayerLevel >= OuroborosLevel;

        if (id == UncoiledFury.CanonicalId)
            return Read(world, RattlingCoilSlot) >= 1;

        if (id == DeathRattle.CanonicalId)
            return serpent == ViperSerpentCombo.DeathRattle;

        if (id == LastLash.CanonicalId)
            return serpent == ViperSerpentCombo.LastLash;

        if (id == FirstLegacy.CanonicalId)
            return serpent == ViperSerpentCombo.FirstLegacy;

        if (id == SecondLegacy.CanonicalId)
            return serpent == ViperSerpentCombo.SecondLegacy;

        if (id == ThirdLegacy.CanonicalId)
            return serpent == ViperSerpentCombo.ThirdLegacy;

        if (id == FourthLegacy.CanonicalId)
            return serpent == ViperSerpentCombo.FourthLegacy;

        var pendingTwinMask = Read(world, PendingTwinMaskSlot);
        if (id == TwinfangBite.CanonicalId)
            return (pendingTwinMask & TwinfangCoilPendingBit) != 0 || world.HasPlayerStatus(HuntersVenomStatus);

        if (id == TwinbloodBite.CanonicalId)
            return (pendingTwinMask & TwinbloodCoilPendingBit) != 0 || world.HasPlayerStatus(SwiftskinsVenomStatus);

        if (id == TwinfangThresh.CanonicalId)
            return (pendingTwinMask & TwinfangDenPendingBit) != 0 || world.HasPlayerStatus(FellhuntersVenomStatus);

        if (id == TwinbloodThresh.CanonicalId)
            return (pendingTwinMask & TwinbloodDenPendingBit) != 0 || world.HasPlayerStatus(FellskinsVenomStatus);

        if (id == UncoiledTwinfang.CanonicalId)
            return world.HasPlayerStatus(PoisedForTwinfangStatus);

        if (id == UncoiledTwinblood.CanonicalId)
            return world.HasPlayerStatus(PoisedForTwinbloodStatus);

        return null;
    }

    public int? AdjustPotency(uint id, int basePotency, ISimulatedWorldView world)
    {
        if (id == SteelFangs.CanonicalId && world.HasPlayerStatus(HonedSteelStatus))
            return basePotency + 100;
        if (id == ReavingFangs.CanonicalId && world.HasPlayerStatus(HonedReaversStatus))
            return basePotency + 100;
        if (id == SteelMaw.CanonicalId && world.HasPlayerStatus(HonedSteelStatus))
            return basePotency + 20;
        if (id == ReavingMaw.CanonicalId && world.HasPlayerStatus(HonedReaversStatus))
            return basePotency + 20;

        if (id == FlankstingStrike.CanonicalId && world.HasPlayerStatus(FlankstungVenomStatus))
            return basePotency + 100;
        if (id == FlanksbaneFang.CanonicalId && world.HasPlayerStatus(FlanksbaneVenomStatus))
            return basePotency + 100;
        if (id == HindstingStrike.CanonicalId && world.HasPlayerStatus(HindstungVenomStatus))
            return basePotency + 100;
        if (id == HindsbaneFang.CanonicalId && world.HasPlayerStatus(HindsbaneVenomStatus))
            return basePotency + 100;

        if (id == JaggedMaw.CanonicalId && world.HasPlayerStatus(GrimhuntersVenomStatus))
            return basePotency + 40;
        if (id == BloodiedMaw.CanonicalId && world.HasPlayerStatus(GrimskinsVenomStatus))
            return basePotency + 40;

        if (id == TwinfangBite.CanonicalId && world.HasPlayerStatus(HuntersVenomStatus))
            return basePotency + 50;
        if (id == TwinbloodBite.CanonicalId && world.HasPlayerStatus(SwiftskinsVenomStatus))
            return basePotency + 50;
        if (id == TwinfangThresh.CanonicalId && world.HasPlayerStatus(FellhuntersVenomStatus))
            return basePotency + 30;
        if (id == TwinbloodThresh.CanonicalId && world.HasPlayerStatus(FellskinsVenomStatus))
            return basePotency + 30;

        if (id == UncoiledTwinfang.CanonicalId && world.HasPlayerStatus(PoisedForTwinfangStatus))
            return basePotency + 50;
        if (id == UncoiledTwinblood.CanonicalId && world.HasPlayerStatus(PoisedForTwinbloodStatus))
            return basePotency + 50;

        return null;
    }

    public void ApplyAfterAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        var level = world.PlayerLevel;
        var coilCap = level >= EnhancedRattleLevel ? RattlingCoilCap : BaseRattlingCoilCap;

        if (id == SteelFangs.CanonicalId || id == SteelMaw.CanonicalId)
        {
            mutator.RemovePlayerStatus(HonedSteelStatus);
            if (level >= ReavingFangsLevel)
                mutator.ApplyPlayerStatus(HonedReaversStatus, HonedDurationMs);
            return;
        }

        if (id == ReavingFangs.CanonicalId || id == ReavingMaw.CanonicalId)
        {
            mutator.RemovePlayerStatus(HonedReaversStatus);
            mutator.ApplyPlayerStatus(HonedSteelStatus, HonedDurationMs);
            return;
        }

        if (id == HuntersSting.CanonicalId || id == HuntersBite.CanonicalId)
        {
            mutator.ApplyPlayerStatus(HuntersInstinctStatus, BuffDurationMs);
            return;
        }

        if (id == SwiftskinsSting.CanonicalId || id == SwiftskinsBite.CanonicalId)
        {
            mutator.ApplyPlayerStatus(SwiftscaledStatus, BuffDurationMs);
            return;
        }

        if (id == FlankstingStrike.CanonicalId)
        {
            FinishSingleCombo(world, mutator, FlankstungVenomStatus, HindstungVenomStatus, level);
            return;
        }

        if (id == FlanksbaneFang.CanonicalId)
        {
            FinishSingleCombo(world, mutator, FlanksbaneVenomStatus, HindsbaneVenomStatus, level);
            return;
        }

        if (id == HindstingStrike.CanonicalId)
        {
            FinishSingleCombo(world, mutator, HindstungVenomStatus, FlanksbaneVenomStatus, level);
            return;
        }

        if (id == HindsbaneFang.CanonicalId)
        {
            FinishSingleCombo(world, mutator, HindsbaneVenomStatus, FlankstungVenomStatus, level);
            return;
        }

        if (id == JaggedMaw.CanonicalId)
        {
            FinishAoeCombo(world, mutator, GrimhuntersVenomStatus, GrimskinsVenomStatus, level);
            return;
        }

        if (id == BloodiedMaw.CanonicalId)
        {
            FinishAoeCombo(world, mutator, GrimskinsVenomStatus, GrimhuntersVenomStatus, level);
            return;
        }

        if (id == Vicewinder.CanonicalId)
        {
            if (level >= UncoiledFuryLevel)
                AddClamped(world, mutator, RattlingCoilSlot, 1, coilCap);
            mutator.TryWriteCustomGaugeField(DreadComboSlot, (int)ViperDreadCombo.Dreadwinder);
            return;
        }

        if (id == Vicepit.CanonicalId)
        {
            if (level >= UncoiledFuryLevel)
                AddClamped(world, mutator, RattlingCoilSlot, 1, coilCap);
            mutator.TryWriteCustomGaugeField(DreadComboSlot, (int)ViperDreadCombo.PitOfDread);
            return;
        }

        if (id == HuntersCoil.CanonicalId)
        {
            mutator.ApplyPlayerStatus(HuntersInstinctStatus, BuffDurationMs);
            ApplySingleCoilTwin(world, mutator, grantHunters: true);
            if (level >= ReawakenLevel)
                AddClamped(world, mutator, SerpentOfferingSlot, 5, SerpentOfferingCap);
            var dread = (ViperDreadCombo)Read(world, DreadComboSlot);
            var next = dread == ViperDreadCombo.Dreadwinder ? ViperDreadCombo.HuntersCoil : ViperDreadCombo.None;
            mutator.TryWriteCustomGaugeField(DreadComboSlot, (int)next);
            return;
        }

        if (id == SwiftskinsCoil.CanonicalId)
        {
            mutator.ApplyPlayerStatus(SwiftscaledStatus, BuffDurationMs);
            ApplySingleCoilTwin(world, mutator, grantHunters: false);
            if (level >= ReawakenLevel)
                AddClamped(world, mutator, SerpentOfferingSlot, 5, SerpentOfferingCap);
            var dread = (ViperDreadCombo)Read(world, DreadComboSlot);
            var next = dread == ViperDreadCombo.Dreadwinder ? ViperDreadCombo.SwiftskinsCoil : ViperDreadCombo.None;
            mutator.TryWriteCustomGaugeField(DreadComboSlot, (int)next);
            return;
        }

        if (id == HuntersDen.CanonicalId)
        {
            mutator.ApplyPlayerStatus(HuntersInstinctStatus, BuffDurationMs);
            ApplyAoeDenTwin(world, mutator, grantFellhunter: true);
            if (level >= ReawakenLevel)
                AddClamped(world, mutator, SerpentOfferingSlot, 5, SerpentOfferingCap);
            var dread = (ViperDreadCombo)Read(world, DreadComboSlot);
            var next = dread == ViperDreadCombo.PitOfDread ? ViperDreadCombo.HuntersDen : ViperDreadCombo.None;
            mutator.TryWriteCustomGaugeField(DreadComboSlot, (int)next);
            return;
        }

        if (id == SwiftskinsDen.CanonicalId)
        {
            mutator.ApplyPlayerStatus(SwiftscaledStatus, BuffDurationMs);
            ApplyAoeDenTwin(world, mutator, grantFellhunter: false);
            if (level >= ReawakenLevel)
                AddClamped(world, mutator, SerpentOfferingSlot, 5, SerpentOfferingCap);
            var dread = (ViperDreadCombo)Read(world, DreadComboSlot);
            var next = dread == ViperDreadCombo.PitOfDread ? ViperDreadCombo.SwiftskinsDen : ViperDreadCombo.None;
            mutator.TryWriteCustomGaugeField(DreadComboSlot, (int)next);
            return;
        }

        if (id == TwinfangBite.CanonicalId)
        {
            var nextMask = Read(world, PendingTwinMaskSlot) & ~TwinfangCoilPendingBit;
            mutator.TryWriteCustomGaugeField(PendingTwinMaskSlot, nextMask);
            mutator.RemovePlayerStatus(HuntersVenomStatus);
            if ((nextMask & TwinbloodCoilPendingBit) != 0 && !world.HasPlayerStatus(SwiftskinsVenomStatus))
                mutator.ApplyPlayerStatus(SwiftskinsVenomStatus, TwinVenomDurationMs);
            return;
        }

        if (id == TwinbloodBite.CanonicalId)
        {
            var nextMask = Read(world, PendingTwinMaskSlot) & ~TwinbloodCoilPendingBit;
            mutator.TryWriteCustomGaugeField(PendingTwinMaskSlot, nextMask);
            mutator.RemovePlayerStatus(SwiftskinsVenomStatus);
            if ((nextMask & TwinfangCoilPendingBit) != 0 && !world.HasPlayerStatus(HuntersVenomStatus))
                mutator.ApplyPlayerStatus(HuntersVenomStatus, TwinVenomDurationMs);
            return;
        }

        if (id == TwinfangThresh.CanonicalId)
        {
            var nextMask = Read(world, PendingTwinMaskSlot) & ~TwinfangDenPendingBit;
            mutator.TryWriteCustomGaugeField(PendingTwinMaskSlot, nextMask);
            mutator.RemovePlayerStatus(FellhuntersVenomStatus);
            if ((nextMask & TwinbloodDenPendingBit) != 0 && !world.HasPlayerStatus(FellskinsVenomStatus))
                mutator.ApplyPlayerStatus(FellskinsVenomStatus, TwinVenomDurationMs);
            return;
        }

        if (id == TwinbloodThresh.CanonicalId)
        {
            var nextMask = Read(world, PendingTwinMaskSlot) & ~TwinbloodDenPendingBit;
            mutator.TryWriteCustomGaugeField(PendingTwinMaskSlot, nextMask);
            mutator.RemovePlayerStatus(FellskinsVenomStatus);
            if ((nextMask & TwinfangDenPendingBit) != 0 && !world.HasPlayerStatus(FellhuntersVenomStatus))
                mutator.ApplyPlayerStatus(FellhuntersVenomStatus, TwinVenomDurationMs);
            return;
        }

        if (id == UncoiledFury.CanonicalId)
        {
            AddClamped(world, mutator, RattlingCoilSlot, -1, coilCap);
            if (level >= UncoiledTwinLevel)
                mutator.ApplyPlayerStatus(PoisedForTwinfangStatus, PoisedDurationMs);
            return;
        }

        if (id == UncoiledTwinfang.CanonicalId)
        {
            mutator.RemovePlayerStatus(PoisedForTwinfangStatus);
            mutator.ApplyPlayerStatus(PoisedForTwinbloodStatus, PoisedDurationMs);
            return;
        }

        if (id == UncoiledTwinblood.CanonicalId)
        {
            mutator.RemovePlayerStatus(PoisedForTwinbloodStatus);
            return;
        }

        if (id == DeathRattle.CanonicalId || id == LastLash.CanonicalId
            || id == FirstLegacy.CanonicalId || id == SecondLegacy.CanonicalId
            || id == ThirdLegacy.CanonicalId || id == FourthLegacy.CanonicalId)
        {
            mutator.TryWriteCustomGaugeField(SerpentComboSlot, (int)ViperSerpentCombo.None);
            return;
        }

        if (id == SerpentsIre.CanonicalId)
        {
            AddClamped(world, mutator, RattlingCoilSlot, 1, coilCap);
            if (level >= ReawakenLevel)
                mutator.ApplyPlayerStatus(ReadyToReawakenStatus, ReadyToReawakenDurationMs);
            return;
        }

        if (id == Reawaken.CanonicalId)
        {
            if (world.HasPlayerStatus(ReadyToReawakenStatus))
                mutator.RemovePlayerStatus(ReadyToReawakenStatus);
            else
                AddClamped(world, mutator, SerpentOfferingSlot, -ReawakenCost, SerpentOfferingCap);

            mutator.ApplyPlayerStatus(ReawakenedStatus, ReawakenedDurationMs);
            var tribute = level >= OuroborosLevel ? AnguineTributeCap : BaseAnguineTributeCap;
            mutator.TryWriteCustomGaugeField(AnguineTributeSlot, tribute);
            return;
        }

        if (id == FirstGeneration.CanonicalId)
        {
            AdvanceGeneration(world, mutator, ViperSerpentCombo.FirstLegacy, level);
            return;
        }

        if (id == SecondGeneration.CanonicalId)
        {
            AdvanceGeneration(world, mutator, ViperSerpentCombo.SecondLegacy, level);
            return;
        }

        if (id == ThirdGeneration.CanonicalId)
        {
            AdvanceGeneration(world, mutator, ViperSerpentCombo.ThirdLegacy, level);
            return;
        }

        if (id == FourthGeneration.CanonicalId)
        {
            AdvanceGeneration(world, mutator, ViperSerpentCombo.FourthLegacy, level);
            if (level < OuroborosLevel)
                mutator.RemovePlayerStatus(ReawakenedStatus);
            return;
        }

        if (id == Ouroboros.CanonicalId)
        {
            mutator.TryWriteCustomGaugeField(AnguineTributeSlot, 0);
            mutator.RemovePlayerStatus(ReawakenedStatus);
        }
    }

    private static void FinishSingleCombo(
        ISimulatedWorldView world,
        ISimulatedWorldMutator mutator,
        uint consumedVenom,
        uint grantedVenom,
        byte level)
    {
        mutator.RemovePlayerStatus(FlankstungVenomStatus);
        mutator.RemovePlayerStatus(FlanksbaneVenomStatus);
        mutator.RemovePlayerStatus(HindstungVenomStatus);
        mutator.RemovePlayerStatus(HindsbaneVenomStatus);
        _ = consumedVenom;
        mutator.ApplyPlayerStatus(grantedVenom, HonedDurationMs);

        if (level >= DeathRattleLevel)
            mutator.TryWriteCustomGaugeField(SerpentComboSlot, (int)ViperSerpentCombo.DeathRattle);
        if (level >= ReawakenLevel)
            AddClamped(world, mutator, SerpentOfferingSlot, 10, SerpentOfferingCap);
    }

    private static void FinishAoeCombo(
        ISimulatedWorldView world,
        ISimulatedWorldMutator mutator,
        uint consumedVenom,
        uint grantedVenom,
        byte level)
    {
        mutator.RemovePlayerStatus(GrimhuntersVenomStatus);
        mutator.RemovePlayerStatus(GrimskinsVenomStatus);
        _ = consumedVenom;
        mutator.ApplyPlayerStatus(grantedVenom, HonedDurationMs);

        if (level >= LastLashLevel)
            mutator.TryWriteCustomGaugeField(SerpentComboSlot, (int)ViperSerpentCombo.LastLash);
        if (level >= ReawakenLevel)
            AddClamped(world, mutator, SerpentOfferingSlot, 10, SerpentOfferingCap);
    }

    private static void ApplySingleCoilTwin(ISimulatedWorldView world, ISimulatedWorldMutator mutator, bool grantHunters)
    {
        if (grantHunters)
        {
            mutator.RemovePlayerStatus(SwiftskinsVenomStatus);
            mutator.ApplyPlayerStatus(HuntersVenomStatus, TwinVenomDurationMs);
        }
        else
        {
            mutator.RemovePlayerStatus(HuntersVenomStatus);
            mutator.ApplyPlayerStatus(SwiftskinsVenomStatus, TwinVenomDurationMs);
        }

        mutator.TryWriteCustomGaugeField(PendingTwinMaskSlot, Read(world, PendingTwinMaskSlot) | CoilPendingBits);
    }

    private static void ApplyAoeDenTwin(ISimulatedWorldView world, ISimulatedWorldMutator mutator, bool grantFellhunter)
    {
        if (grantFellhunter)
        {
            mutator.RemovePlayerStatus(FellskinsVenomStatus);
            mutator.ApplyPlayerStatus(FellhuntersVenomStatus, TwinVenomDurationMs);
        }
        else
        {
            mutator.RemovePlayerStatus(FellhuntersVenomStatus);
            mutator.ApplyPlayerStatus(FellskinsVenomStatus, TwinVenomDurationMs);
        }

        mutator.TryWriteCustomGaugeField(PendingTwinMaskSlot, Read(world, PendingTwinMaskSlot) | DenPendingBits);
    }

    private static void AdvanceGeneration(
        ISimulatedWorldView world,
        ISimulatedWorldMutator mutator,
        ViperSerpentCombo legacy,
        byte level)
    {
        var current = Read(world, AnguineTributeSlot);
        mutator.TryWriteCustomGaugeField(AnguineTributeSlot, Math.Max(0, current - 1));
        if (level >= LegacyLevel)
            mutator.TryWriteCustomGaugeField(SerpentComboSlot, (int)legacy);
    }

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static void AddClamped(ISimulatedWorldView world, ISimulatedWorldMutator mutator, byte slot, int delta, int cap) =>
        mutator.TryWriteCustomGaugeField(slot, Math.Clamp(Read(world, slot) + delta, 0, cap));
}
