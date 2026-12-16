using static AEAssist4.Jobs.Gunbreaker.GunbreakerActions;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerGaugeModel;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts;

namespace AEAssist4.Jobs.Gunbreaker;

/// <summary>结算绝枪战士晶壤、烈牙连击、续剑与狮心三连的模拟钩子。</summary>
internal sealed class GunbreakerSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint actionId, ISimulatedWorldView world)
    {
        var ammo = Read(world, AmmoSlot);
        var step = Read(world, AmmoComboStepSlot);

        return actionId switch
        {
            16162 or 16163 => ammo >= 1,
            25760 => ammo >= 2,
            16146 => ammo >= 1,
            16147 => step == 1,
            16150 => step == 2,
            36937 => world.HasPlayerStatus(ReadyToReignStatus),
            36938 => step == 3,
            36939 => step == 4,
            _ => null
        };
    }

    public void ApplyAfterAction(uint actionId, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        var level = world.PlayerLevel;
        var baseCap = MaxAmmo(level);
        var cap = world.HasPlayerStatus(BloodfestCapStatus) ? (byte)(2 * baseCap) : baseCap;
        var step = Read(world, AmmoComboStepSlot);

        switch (actionId)
        {
            case 16145: // 迅连斩
                if (world.LastComboActionId == SolidBarrel.CanonicalId && cap > 0)
                    AddAmmo(world, mutator, 1, cap);
                ClearReignStep(step, mutator);
                break;

            case 16149: // 恶魔杀
                if (world.LastComboActionId == DemonSlaughter.CanonicalId && cap > 0)
                    AddAmmo(world, mutator, 1, cap);
                ClearReignStep(step, mutator);
                break;

            case 16137 or 16139 or 16141: // 基础起手/二段连击会打断未完成的狮心连
                ClearReignStep(step, mutator);
                break;

            case 16162: // 爆发击
                AddAmmo(world, mutator, -1, cap);
                ClearReignStep(step, mutator);
                break;

            case 16163: // 命运之环
                AddAmmo(world, mutator, -1, cap);
                ClearReignStep(step, mutator);
                break;

            case 25760: // 倍攻
                AddAmmo(world, mutator, -2, cap);
                ClearReignStep(step, mutator);
                break;

            case 16146: // 烈牙
                AddAmmo(world, mutator, -1, cap);
                mutator.TryWriteCustomGaugeField(AmmoComboStepSlot, 1);
                break;

            case 16147: // 猛兽爪
                mutator.TryWriteCustomGaugeField(AmmoComboStepSlot, 2);
                break;

            case 16150: // 凶禽爪
                mutator.TryWriteCustomGaugeField(AmmoComboStepSlot, 0);
                break;

            case 16164: // 血壤
                mutator.ApplyPlayerStatus(BloodfestCapStatus, 30_000);
                AddAmmo(world, mutator, baseCap, (byte)(2 * baseCap));
                break;

            case 36937: // 崛起之心
                mutator.RemovePlayerStatus(ReadyToReignStatus);
                mutator.TryWriteCustomGaugeField(AmmoComboStepSlot, 3);
                break;

            case 36938: // 支配之心
                mutator.TryWriteCustomGaugeField(AmmoComboStepSlot, 4);
                break;

            case 36939: // 终结之心
                mutator.TryWriteCustomGaugeField(AmmoComboStepSlot, 0);
                break;
        }
    }

    private static void ClearReignStep(int currentStep, ISimulatedWorldMutator mutator)
    {
        if (currentStep >= 3)
            mutator.TryWriteCustomGaugeField(AmmoComboStepSlot, 0);
    }

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static void AddAmmo(ISimulatedWorldView world, ISimulatedWorldMutator mutator, int delta, byte cap) =>
        mutator.TryWriteCustomGaugeField(AmmoSlot, Math.Clamp(Read(world, AmmoSlot) + delta, 0, cap));
}
