using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Scholar.ScholarActions;
using static AEAssist4.Jobs.Scholar.ScholarGaugeModel;
using static AEAssist4.Jobs.Scholar.ScholarJobFacts;

namespace AEAssist4.Jobs.Scholar;

/// <summary>结算学者以太超流、妖精量谱、秘策、转化、炽天召唤与炽天附体等机制。</summary>
internal sealed class ScholarSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint id, ISimulatedWorldView world)
    {
        var aetherflow = Read(world, AetherflowSlot);
        var fairyGauge = Read(world, FairyGaugeSlot);
        var seraphMs = Read(world, SeraphTimerSlot);
        var hasPet = Read(world, HasPetSlot) != 0;
        var dissipation = world.HasPlayerStatus(DissipationStatus);
        var seraphism = world.HasPlayerStatus(SeraphismStatus);

        return id switch
        {
            167 or 188 or 189 => aetherflow > 0, // 能量吸收、野战治疗阵、生命活性法
            3583 or 7434 => aetherflow > 0 || world.HasPlayerStatus(RecitationStatus), // 不屈、深谋（秘策可免耗）
            3587 => hasPet && world.InCombat && seraphMs <= 0 && !dissipation && !seraphism, // 转化
            7437 => hasPet && fairyGauge >= 10 && seraphMs <= 0 && !dissipation, // 以太契约
            16537 or 16538 => hasPet && !dissipation, // 仙光的低语、异想的幻光
            16543 => hasPet && seraphMs <= 0 && !dissipation, // 异想的祥光
            16545 => hasPet && seraphMs <= 0 && !dissipation, // 炽天召唤
            16546 => seraphMs > 0, // 慰藉
            37014 => hasPet && world.InCombat && !dissipation, // 炽天附体
            17215 => !dissipation && seraphMs <= 0, // 朝日召唤
            _ => null
        };
    }

    public int? AdjustRecastMs(uint id, int baseRecastMs, ISimulatedWorldView world)
    {
        if (id == EmergencyTactics.CanonicalId && world.HasPlayerStatus(SeraphismStatus))
            return 1_000;
        return null;
    }

    public long? AdjustCastMs(uint id, long castMs, ISimulatedWorldView world)
    {
        if (world.HasPlayerStatus(SeraphismStatus)
            && (id == Adloquium.CanonicalId || id == Succor.CanonicalId || id == ConcitationId))
            return 0;
        return null;
    }

    public void ApplyAfterAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        switch (id)
        {
            case 17215: // 朝日召唤读条完成
                mutator.TryWriteCustomGaugeField(HasPetSlot, 1);
                break;

            case 166: // 以太超流：回蓝在表内（20% MaxMp），这里填充 3 层以太超流
            case 3587: // 转化：填充 3 层以太超流
                if (id == Dissipation.CanonicalId)
                    mutator.TryWriteCustomGaugeField(FairyReturnSlot, ScholarActionTable.DissipationDurationMs);
                mutator.TryWriteCustomGaugeField(AetherflowSlot, AetherflowCap);
                break;

            case 167: // 能量吸收
            case 188: // 野战治疗阵
            case 189: // 生命活性法
                SpendAetherflowAndGainFairy(world, mutator);
                break;

            case 3583: // 不屈不挠之策
            case 7434: // 深谋远虑之策
                if (world.HasPlayerStatus(RecitationStatus))
                    mutator.RemovePlayerStatus(RecitationStatus);
                else
                    SpendAetherflowAndGainFairy(world, mutator);
                break;

            case 185: // 鼓舞激励之策
            case 186: // 士气高扬之策
            case ConcitationId: // 意气轩昂之策
            case ManifestationId: // 显灵之策
            case AccessionId: // 降临之策
                if (world.HasPlayerStatus(RecitationStatus))
                    mutator.RemovePlayerStatus(RecitationStatus);
                if (world.HasPlayerStatus(EmergencyTacticsStatus))
                    mutator.RemovePlayerStatus(EmergencyTacticsStatus);
                break;

            case 7437: // 以太契约
                Add(world, mutator, FairyGaugeSlot, -10, FairyGaugeCap);
                break;

            case 16545: // 炽天召唤
                mutator.TryWriteCustomGaugeField(SeraphTimerSlot, (int)SeraphMaxDurationMs);
                break;

            case 37014: // 炽天附体：重置应急战术冷却
                mutator.AdvanceActionRecastMs(EmergencyTactics.CanonicalId, 15_000);
                break;
        }
    }

    private static void SpendAetherflowAndGainFairy(ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        Add(world, mutator, AetherflowSlot, -1, AetherflowCap);
        if (world.PlayerLevel >= FairyGaugeLevel && Read(world, HasPetSlot) != 0 && !world.HasPlayerStatus(DissipationStatus))
            Add(world, mutator, FairyGaugeSlot, FairyGaugeGain, FairyGaugeCap);
    }

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static void Add(ISimulatedWorldView world, ISimulatedWorldMutator mutator, byte slot, int delta, int max) =>
        mutator.TryWriteCustomGaugeField(slot, Math.Clamp(Read(world, slot) + delta, 0, max));
}
