using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using static AEAssist4.Jobs.DarkKnight.DarkKnightGaugeModel;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist4.Jobs.DarkKnight;

/// <summary>结算暗黑骑士的血乱连击、暗血消耗与获取、暗黑续期、暗技与掠影示现。</summary>
internal sealed class DarkKnightSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint id, ISimulatedWorldView world) => id switch
    {
        7392 or 7391 => CanUseBaseBloodSpender(world),
        16466 or 16469 or 16467 or 16470 => Read(world, HasDarkArtsSlot) > 0 || world.PlayerMp >= DarkArtsMpCost,
        36928 => world.PlayerLevel >= DeliriumComboLevel
            && world.HasPlayerStatus(Delirium3836Status)
            && Read(world, DeliriumStepSlot) == 0,
        36929 => world.PlayerLevel >= DeliriumComboLevel
            && world.HasPlayerStatus(Delirium3836Status)
            && Read(world, DeliriumStepSlot) == 1,
        36930 => world.PlayerLevel >= DeliriumComboLevel
            && world.HasPlayerStatus(Delirium3836Status)
            && Read(world, DeliriumStepSlot) == 2,
        36931 => world.PlayerLevel >= DeliriumComboLevel
            && world.HasPlayerStatus(Delirium3836Status),
        25757 => Read(world, DarksideRemainingMsSlot) > 0,
        25755 => world.HasPlayerStatus(SaltedEarthStatus),
        36932 => world.HasPlayerStatus(ScornStatus),
        _ => null
    };

    public void ApplyAfterAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        if (IsGcd(id) && world.HasPlayerStatus(BloodWeaponStatus))
        {
            mutator.RemovePlayerStatus(BloodWeaponStatus, singleStack: true);
            mutator.ModifyMp(BloodWeaponMpGain);
            if (world.PlayerLevel >= BloodspillerLevel)
                Add(world, mutator, BloodSlot, BloodWeaponBloodGain);
        }

        switch (id)
        {
            case 3623:
                if (world.LastComboActionId == SyphonStrike.CanonicalId)
                    mutator.ModifyMp(ComboMpGain);
                break;
            case 16468:
                if (world.LastComboActionId == StalwartSoul.CanonicalId)
                    mutator.ModifyMp(ComboMpGain);
                break;
            case 3641 or 3643:
                mutator.ModifyMp(CarveAndSpitMpGain);
                break;
            case 16466 or 16469 or 16467 or 16470:
            {
                var darkside = Read(world, DarksideRemainingMsSlot);
                mutator.TryWriteCustomGaugeField(DarksideRemainingMsSlot, (int)Math.Min(DarksideMaxMs, darkside + DarksideAddMs));
                if (Read(world, HasDarkArtsSlot) > 0)
                    mutator.TryWriteCustomGaugeField(HasDarkArtsSlot, 0);
                else
                    mutator.ModifyMp(-(long)DarkArtsMpCost);
                break;
            }
            case 7392 or 7391:
                if (world.PlayerLevel >= DeliriumLevel && world.HasPlayerStatus(Delirium1972Status))
                {
                    mutator.RemovePlayerStatus(Delirium1972Status, singleStack: true);
                    mutator.ModifyMp(id == 7391 ? DeliriumAoeMpGain : DeliriumSingleMpGain);
                }
                else
                {
                    Add(world, mutator, BloodSlot, -BloodCost);
                }
                break;
            case 36928:
            {
                var stacks = world.PlayerStatusStacks(Delirium3836Status);
                mutator.RemovePlayerStatus(Delirium3836Status, singleStack: true);
                mutator.ModifyMp(DeliriumSingleMpGain);
                mutator.TryWriteCustomGaugeField(DeliriumStepSlot, stacks <= 1 ? 0 : 1);
                break;
            }
            case 36929:
            {
                var stacks = world.PlayerStatusStacks(Delirium3836Status);
                mutator.RemovePlayerStatus(Delirium3836Status, singleStack: true);
                mutator.ModifyMp(DeliriumSingleMpGain);
                mutator.TryWriteCustomGaugeField(DeliriumStepSlot, stacks <= 1 ? 0 : 2);
                break;
            }
            case 36930:
                mutator.RemovePlayerStatus(Delirium3836Status, singleStack: true);
                mutator.ModifyMp(DeliriumSingleMpGain);
                mutator.TryWriteCustomGaugeField(DeliriumStepSlot, 0);
                break;
            case 36931:
            {
                var stacks = world.PlayerStatusStacks(Delirium3836Status);
                mutator.RemovePlayerStatus(Delirium3836Status, singleStack: true);
                mutator.ModifyMp(DeliriumAoeMpGain);
                if (stacks <= 1)
                    mutator.TryWriteCustomGaugeField(DeliriumStepSlot, 0);
                break;
            }
            case 3625 or 7390:
                mutator.TryWriteCustomGaugeField(DeliriumStepSlot, 0);
                break;
            case 16472:
                mutator.TryWriteCustomGaugeField(ShadowRemainingMsSlot, (int)ShadowDurationMs);
                if (world.PlayerLevel >= DisesteemLevel)
                    mutator.ApplyPlayerStatus(ScornStatus, ScornDurationMs);
                break;
            case 36932:
                mutator.RemovePlayerStatus(ScornStatus);
                break;
        }
    }

    private static bool CanUseBaseBloodSpender(ISimulatedWorldView world)
    {
        if (world.PlayerLevel >= DeliriumComboLevel)
            return !world.HasPlayerStatus(Delirium3836Status) && Read(world, BloodSlot) >= BloodCost;
        if (world.PlayerLevel >= DeliriumLevel && world.HasPlayerStatus(Delirium1972Status))
            return true;
        return Read(world, BloodSlot) >= BloodCost;
    }

    private static bool IsGcd(uint id) => id is 3617 or 3623 or 3632 or 3624 or 3621 or 16468
        or 7392 or 7391 or 36928 or 36929 or 36930 or 36931 or 36932;

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static void Add(ISimulatedWorldView world, ISimulatedWorldMutator mutator, byte slot, int delta) =>
        mutator.TryWriteCustomGaugeField(slot, Math.Clamp(Read(world, slot) + delta, 0, Fields[slot].MaxValue));
}
