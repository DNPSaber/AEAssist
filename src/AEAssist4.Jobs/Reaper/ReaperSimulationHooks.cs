using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Reaper.ReaperGaugeModel;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist4.Jobs.Reaper;

/// <summary>结算钐镰客灵魂、魂衣、虚空魂、夜游魂衣状态机与 7.58 神秘环/处刑人/完人逻辑。</summary>
internal sealed class ReaperSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint actionId, ISimulatedWorldView world)
    {
        var enshrouded = world.HasPlayerStatus(EnshroudedStatus);
        var lemure = Read(world, LemureShroudSlot);
        var voidShroud = Read(world, VoidShroudSlot);
        var soul = Read(world, SoulSlot);
        var shroud = Read(world, ShroudSlot);

        return actionId switch
        {
            VoidReapingId or CrossReapingId or GrimReapingId or CommunioId => enshrouded && lemure >= 1,
            LemuresSliceId or LemuresScytheId => enshrouded && voidShroud >= VoidShroudCost,
            SacrificiumId => enshrouded && world.HasPlayerStatus(OblatioStatus),

            EnshroudId => !enshrouded && (shroud >= ShroudCost || world.HasPlayerStatus(IdealHostStatus)),
            BloodStalkId => !enshrouded && soul >= SoulCost
                && !world.HasPlayerStatus(EnhancedGibbetStatus) && !world.HasPlayerStatus(EnhancedGallowsStatus),
            UnveiledGibbetId => !enshrouded && soul >= SoulCost && world.HasPlayerStatus(EnhancedGibbetStatus),
            UnveiledGallowsId => !enshrouded && soul >= SoulCost && world.HasPlayerStatus(EnhancedGallowsStatus),
            GrimSwatheId => !enshrouded && soul >= SoulCost,
            GluttonyId => !enshrouded && soul >= SoulCost && !world.HasPlayerStatus(OblatioStatus),

            GibbetId or GallowsId or GuillotineId => !enshrouded
                && world.HasPlayerStatus(SoulReaverStatus) && !world.HasPlayerStatus(ExecutionerStatus),
            ExecutionersGibbetId or ExecutionersGallowsId or ExecutionersGuillotineId => !enshrouded
                && world.HasPlayerStatus(ExecutionerStatus),

            PlentifulHarvestId => !world.HasPlayerStatus(BloodsownCircleStatus) && world.HasPlayerStatus(ImmortalSacrificeStatus),
            PerfectioId => world.HasPlayerStatus(PerfectioParataStatus),
            SoulsowId => !world.HasPlayerStatus(SoulsowStatus),
            HarvestMoonId => world.HasPlayerStatus(SoulsowStatus),
            RegressId => world.HasPlayerStatus(ThresholdStatus),
            _ => null
        };
    }

    public int? AdjustPotency(uint actionId, int basePotency, ISimulatedWorldView world) => actionId switch
    {
        GibbetId or ExecutionersGibbetId when world.HasPlayerStatus(EnhancedGibbetStatus) => basePotency + 60,
        GallowsId or ExecutionersGallowsId when world.HasPlayerStatus(EnhancedGallowsStatus) => basePotency + 60,
        VoidReapingId when world.HasPlayerStatus(EnhancedVoidReapingStatus) => basePotency + 60,
        CrossReapingId when world.HasPlayerStatus(EnhancedCrossReapingStatus) => basePotency + 60,
        PlentifulHarvestId => 720 + (Math.Clamp(world.PlayerStatusStacks(ImmortalSacrificeStatus), 1, ImmortalSacrificeCap) - 1) * 40,
        _ => null
    };

    public int? AdjustRecastMs(uint actionId, int baseRecastMs, ISimulatedWorldView world) => actionId switch
    {
        VoidReapingId or CrossReapingId or GrimReapingId => (int)ReapingGcdMs,
        SoulSliceId or SoulScytheId => (int)SoulActionRecastMs,
        _ => null
    };

    public long? AdjustCastMs(uint actionId, long castMs, ISimulatedWorldView world) => actionId switch
    {
        SoulsowId => world.InCombat ? 5_000 : 0,
        HarpeId when world.HasPlayerStatus(EnhancedHarpeStatus) => 0,
        _ => null
    };

    public void ApplyAfterAction(uint actionId, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        if (IsGcdAction(actionId) && !IsReaverOrExecutionerAction(actionId))
        {
            mutator.RemovePlayerStatus(SoulReaverStatus);
            mutator.RemovePlayerStatus(ExecutionerStatus);
        }

        switch (actionId)
        {
            case SliceId:
            case SpinningScytheId:
            case HarvestMoonId:
                if (world.PlayerLevel >= SoulGaugeLevel)
                    AddGauge(world, mutator, SoulSlot, ComboSoulGain);
                break;

            case HarpeId:
                if (world.PlayerLevel >= SoulGaugeLevel)
                    AddGauge(world, mutator, SoulSlot, ComboSoulGain);
                if (world.HasPlayerStatus(EnhancedHarpeStatus))
                {
                    mutator.RemovePlayerStatus(EnhancedHarpeStatus);
                    mutator.AdvanceActionRecastMs(HellsIngressId, HellsGateReductionMs);
                }
                break;

            case WaxingSliceId:
                if (world.PlayerLevel >= SoulGaugeLevel && world.LastComboActionId == WaxingSliceId)
                    AddGauge(world, mutator, SoulSlot, ComboSoulGain);
                break;

            case InfernalSliceId:
                if (world.PlayerLevel >= SoulGaugeLevel && world.LastComboActionId == InfernalSliceId)
                    AddGauge(world, mutator, SoulSlot, ComboSoulGain);
                break;

            case NightmareScytheId:
                if (world.PlayerLevel >= SoulGaugeLevel && world.LastComboActionId == NightmareScytheId)
                    AddGauge(world, mutator, SoulSlot, ComboSoulGain);
                break;

            case SoulSliceId:
            case SoulScytheId:
                AddGauge(world, mutator, SoulSlot, SoulActionGain);
                break;

            case BloodStalkId:
            case UnveiledGibbetId:
            case UnveiledGallowsId:
            case GrimSwatheId:
                AddGauge(world, mutator, SoulSlot, -SoulCost);
                if (world.PlayerLevel >= SoulReaverLevel)
                    mutator.ApplyPlayerStatus(SoulReaverStatus, SoulReaverDurationMs, SoulReaverStacks);
                break;

            case GluttonyId:
                AddGauge(world, mutator, SoulSlot, -SoulCost);
                mutator.ApplyPlayerStatus(
                    world.PlayerLevel >= ExecutionerLevel ? ExecutionerStatus : SoulReaverStatus,
                    SoulReaverDurationMs,
                    GluttonyStacks);
                break;

            case GibbetId:
            case ExecutionersGibbetId:
                mutator.ApplyPlayerStatus(EnhancedGallowsStatus, EnhancedReaverDurationMs);
                if (world.PlayerLevel >= EnshroudLevel)
                    AddGauge(world, mutator, ShroudSlot, ShroudGain);
                break;

            case GallowsId:
            case ExecutionersGallowsId:
                mutator.ApplyPlayerStatus(EnhancedGibbetStatus, EnhancedReaverDurationMs);
                if (world.PlayerLevel >= EnshroudLevel)
                    AddGauge(world, mutator, ShroudSlot, ShroudGain);
                break;

            case GuillotineId:
            case ExecutionersGuillotineId:
                if (world.PlayerLevel >= EnshroudLevel)
                    AddGauge(world, mutator, ShroudSlot, ShroudGain);
                break;

            case EnshroudId:
                if (world.HasPlayerStatus(IdealHostStatus))
                    mutator.RemovePlayerStatus(IdealHostStatus);
                else
                    AddGauge(world, mutator, ShroudSlot, -ShroudCost);

                mutator.RemovePlayerStatus(PerfectioParataStatus);
                mutator.ApplyPlayerStatus(EnshroudedStatus, EnshroudedDurationMs);
                mutator.TryWriteCustomGaugeField(LemureShroudSlot, LemureShroudCap);
                mutator.TryWriteCustomGaugeField(VoidShroudSlot, 0);
                mutator.TryWriteCustomGaugeField(EnshroudedRemainingMsSlot, (int)EnshroudedDurationMs);
                if (world.PlayerLevel >= SacrificiumLevel)
                    mutator.ApplyPlayerStatus(OblatioStatus, EnshroudedDurationMs);
                break;

            case VoidReapingId:
                ConsumeReaping(world, mutator, EnhancedCrossReapingStatus);
                break;

            case CrossReapingId:
                ConsumeReaping(world, mutator, EnhancedVoidReapingStatus);
                break;

            case GrimReapingId:
                ConsumeReaping(world, mutator, 0);
                break;

            case CommunioId:
                EndEnshroud(mutator);
                if (world.PlayerLevel >= PerfectioLevel && world.HasPlayerStatus(PerfectioOccultaStatus))
                {
                    mutator.RemovePlayerStatus(PerfectioOccultaStatus);
                    mutator.ApplyPlayerStatus(PerfectioParataStatus, ProcDurationMs);
                }
                break;

            case LemuresSliceId:
            case LemuresScytheId:
                AddGauge(world, mutator, VoidShroudSlot, -VoidShroudCost);
                break;

            case ArcaneCircleId:
                mutator.ApplyPlayerStatus(ArcaneCircleStatus, ArcaneCircleDurationMs);
                if (world.PlayerLevel >= PlentifulHarvestLevel)
                {
                    mutator.ApplyPlayerStatus(CircleOfSacrificeStatus, CircleOfSacrificeDurationMs);
                    mutator.ApplyPlayerStatus(BloodsownCircleStatus, BloodsownCircleDurationMs);
                    mutator.ApplyPlayerStatus(ImmortalSacrificeStatus, ProcDurationMs, ImmortalSacrificeCap);
                }
                break;

            case PlentifulHarvestId:
                mutator.ApplyPlayerStatus(IdealHostStatus, ProcDurationMs);
                if (world.PlayerLevel >= PerfectioLevel)
                    mutator.ApplyPlayerStatus(PerfectioOccultaStatus, ProcDurationMs);
                break;

            case SoulsowId:
                mutator.ApplyPlayerStatus(SoulsowStatus, int.MaxValue);
                break;

            case HellsIngressId:
            case HellsEgressId:
                mutator.ApplyPlayerStatus(EnhancedHarpeStatus, EnhancedHarpeDurationMs);
                if (world.PlayerLevel >= RegressLevel)
                    mutator.ApplyPlayerStatus(ThresholdStatus, ThresholdDurationMs);
                break;
        }
    }

    private static void ConsumeReaping(ISimulatedWorldView world, ISimulatedWorldMutator mutator, uint nextEnhancedStatus)
    {
        AddGauge(world, mutator, LemureShroudSlot, -1);
        if (world.PlayerLevel >= LemuresLevel)
            AddGauge(world, mutator, VoidShroudSlot, 1);
        if (nextEnhancedStatus != 0)
            mutator.ApplyPlayerStatus(nextEnhancedStatus, ProcDurationMs);
        if (Read(world, LemureShroudSlot) <= 0)
            EndEnshroud(mutator);
    }

    private static void EndEnshroud(ISimulatedWorldMutator mutator)
    {
        mutator.RemovePlayerStatus(EnshroudedStatus);
        mutator.RemovePlayerStatus(OblatioStatus);
        mutator.RemovePlayerStatus(EnhancedVoidReapingStatus);
        mutator.RemovePlayerStatus(EnhancedCrossReapingStatus);
        mutator.TryWriteCustomGaugeField(LemureShroudSlot, 0);
        mutator.TryWriteCustomGaugeField(VoidShroudSlot, 0);
        mutator.TryWriteCustomGaugeField(EnshroudedRemainingMsSlot, 0);
    }

    private static bool IsGcdAction(uint actionId) => actionId is
        SliceId or WaxingSliceId or InfernalSliceId or SpinningScytheId or NightmareScytheId
        or ShadowOfDeathId or WhorlOfDeathId or SoulSliceId or SoulScytheId
        or GibbetId or GallowsId or GuillotineId
        or ExecutionersGibbetId or ExecutionersGallowsId or ExecutionersGuillotineId
        or VoidReapingId or CrossReapingId or GrimReapingId or CommunioId or PerfectioId
        or PlentifulHarvestId or HarpeId or SoulsowId or HarvestMoonId;

    private static bool IsReaverOrExecutionerAction(uint actionId) => actionId is
        GibbetId or GallowsId or GuillotineId
        or ExecutionersGibbetId or ExecutionersGallowsId or ExecutionersGuillotineId;

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static void AddGauge(ISimulatedWorldView world, ISimulatedWorldMutator mutator, byte slot, int delta) =>
        mutator.TryWriteCustomGaugeField(slot, Math.Clamp(Read(world, slot) + delta, 0, Fields[slot].MaxValue));
}
