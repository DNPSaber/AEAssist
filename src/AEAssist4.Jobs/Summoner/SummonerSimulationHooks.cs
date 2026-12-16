using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Summoner.SummonerGaugeModel;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist4.Jobs.Summoner;

/// <summary>结算召唤师亚灵神轮转、三蛮神同调以太、奥义与以太超流。</summary>
internal sealed class SummonerSimulationHooks : IJobSimulationHooks
{
    private const SimulatedGaugeFieldId ReturnSummonFieldId = (SimulatedGaugeFieldId)200;
    private const SimulatedGaugeFieldId DemiCycleStepFieldId = (SimulatedGaugeFieldId)201;
    private const SimulatedGaugeFieldId ActiveDemiFieldId = (SimulatedGaugeFieldId)202;
    private const SimulatedGaugeFieldId DemiAbilityMaskFieldId = (SimulatedGaugeFieldId)203;

    public bool? EvaluateCondition(uint id, ISimulatedWorldView world)
    {
        var attune = ReadSlot(world, AttunementSlot);
        var attuneType = (SummonerAttunement)ReadSlot(world, AttunementTypeSlot);
        var aetherflow = ReadSlot(world, AetherflowSlot);
        var summonMs = ReadSlot(world, SummonRemainingMsSlot);
        var readyMask = ReadSlot(world, ReadyMaskSlot);
        var hasCarbuncle = world.TryReadGaugeField(ReturnSummonFieldId, out var pet) && pet != 0;
        var cycleStep = world.TryReadGaugeField(DemiCycleStepFieldId, out var step) ? step : 0;
        var activeDemi = world.TryReadGaugeField(ActiveDemiFieldId, out var demi) ? (ActiveDemiKind)demi : ActiveDemiKind.None;
        var abilityMask = world.TryReadGaugeField(DemiAbilityMaskFieldId, out var mask) ? mask : 0;
        var phoenixReady = (readyMask & PhoenixReadyBit) != 0;

        return id switch
        {
            // 亚灵神召唤与以太蓄能：需宝石兽同行且当前未处于亚灵神显现中。
            25800 => world.InCombat && hasCarbuncle && summonMs <= 0 && world.PlayerLevel < DreadwyrmTranceLevel,
            3581 => world.InCombat && hasCarbuncle && summonMs <= 0
                && world.PlayerLevel is >= DreadwyrmTranceLevel and < SummonBahamutLevel,
            36992 => hasCarbuncle && summonMs <= 0 && world.PlayerLevel >= SolarBahamutLevel && cycleStep is 0 or 2,
            7427 => hasCarbuncle && summonMs <= 0 && world.PlayerLevel >= SummonBahamutLevel
                && (world.PlayerLevel < SolarBahamutLevel ? !phoenixReady : cycleStep == 1),
            25831 => hasCarbuncle && summonMs <= 0 && world.PlayerLevel >= SummonPhoenixLevel
                && (world.PlayerLevel < SolarBahamutLevel ? phoenixReady : cycleStep == 3),

            // 亚灵神期间 GCD：需处于对应亚灵神附体状态。
            25820 or 25821 => summonMs > 0 && activeDemi is ActiveDemiKind.DreadwyrmTrance or ActiveDemiKind.Bahamut,
            16514 or 16515 => summonMs > 0 && activeDemi == ActiveDemiKind.Phoenix,
            36994 or 36995 => summonMs > 0 && activeDemi == ActiveDemiKind.SolarBahamut,

            // 亚灵神期间能力技。
            3582 => summonMs > 0 && (abilityMask & 1) != 0,
            7429 => summonMs > 0 && activeDemi == ActiveDemiKind.Bahamut && (abilityMask & 2) != 0,
            16516 => summonMs > 0 && activeDemi == ActiveDemiKind.Phoenix && (abilityMask & 2) != 0,
            36998 => summonMs > 0 && activeDemi == ActiveDemiKind.SolarBahamut && (abilityMask & 2) != 0,
            36996 => summonMs > 0 && (abilityMask & 4) != 0,
            25830 => summonMs > 0 && (abilityMask & 8) != 0,

            // 三蛮神召唤：需宝石兽同行、未在亚灵神状态且对应奥秘就绪。
            25802 or 25805 or 25838 => hasCarbuncle && summonMs <= 0 && (readyMask & IfritReadyBit) != 0,
            25803 or 25806 or 25839 => hasCarbuncle && summonMs <= 0 && (readyMask & TitanReadyBit) != 0,
            25804 or 25807 or 25840 => hasCarbuncle && summonMs <= 0 && (readyMask & GarudaReadyBit) != 0,

            // 宝石耀 / 宝石辉：需对应属性以太且非亚灵神期间。
            25808 or 25811 or 25817 or 25823 or 25814 or 25827 or 25832 =>
                summonMs <= 0 && attune > 0 && attuneType == SummonerAttunement.Ifrit,
            25809 or 25812 or 25818 or 25824 or 25815 or 25828 or 25833 =>
                summonMs <= 0 && attune > 0 && attuneType == SummonerAttunement.Titan,
            25810 or 25813 or 25819 or 25825 or 25816 or 25829 or 25834 =>
                summonMs <= 0 && attune > 0 && attuneType == SummonerAttunement.Garuda,

            // 以太超流消耗技。
            181 or 36990 or 3578 => aetherflow > 0,

            // 守护之光：需宝石兽同行且当前未处于亚灵神显现中。
            25799 => hasCarbuncle && summonMs <= 0,

            _ => null
        };
    }

    public int? AdjustPotency(uint id, int basePotency, ISimulatedWorldView world)
    {
        var activeDemi = world.TryReadGaugeField(ActiveDemiFieldId, out var demi) ? (ActiveDemiKind)demi : ActiveDemiKind.None;
        if (activeDemi != ActiveDemiKind.Aethercharge)
            return null;

        return id switch
        {
            163 or 172 or 3579 => basePotency + 50,
            16511 => basePotency + 20,
            _ => null
        };
    }

    public void ApplyAfterAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        // 模拟器未内建战斗内自然回蓝（200 MP / 3s ≈ 167 MP / 2.5s GCD），在 GCD 落点补齐以免长战空蓝。
        if (world.InCombat && IsGcdAction(id))
            mutator.ModifyMp(167);

        switch (id)
        {
            // 亚灵神召唤 / 以太蓄能：清空残留蛮神以太与奥义，按等级赋予三蛮神奥秘。
            case 25800:
            case 3581:
            case 7427:
            case 25831:
            case 36992:
                mutator.TryWriteCustomGaugeField(AttunementSlot, 0);
                mutator.TryWriteCustomGaugeField(AttunementTypeSlot, 0);
                ClearFavorStatuses(mutator);
                var currentMask = ReadSlot(world, ReadyMaskSlot) & (BahamutReadyBit | PhoenixReadyBit);
                var gemBits = (world.PlayerLevel >= SummonRubyLevel ? IfritReadyBit : 0)
                    | (world.PlayerLevel >= SummonTopazLevel ? TitanReadyBit : 0)
                    | (world.PlayerLevel >= SummonEmeraldLevel ? GarudaReadyBit : 0);
                mutator.TryWriteCustomGaugeField(ReadyMaskSlot, currentMask | gemBits);
                break;

            // 三蛮神召唤：消耗奥秘，赋予属性以太，清掉上一段未用完的蛮神奥义。
            case 25802:
            case 25805:
            case 25838:
                ClearFavorStatuses(mutator);
                SetReadyBit(world, mutator, IfritReadyBit, false);
                mutator.TryWriteCustomGaugeField(AttunementTypeSlot, (int)SummonerAttunement.Ifrit);
                mutator.TryWriteCustomGaugeField(AttunementSlot, IfritAttunementCap);
                if (world.PlayerLevel >= ElementalMasteryLevel)
                    mutator.ApplyPlayerStatus(IfritsFavorStatus, int.MaxValue);
                break;

            case 25803:
            case 25806:
            case 25839:
                ClearFavorStatuses(mutator);
                SetReadyBit(world, mutator, TitanReadyBit, false);
                mutator.TryWriteCustomGaugeField(AttunementTypeSlot, (int)SummonerAttunement.Titan);
                mutator.TryWriteCustomGaugeField(AttunementSlot, TitanAttunementCap);
                break;

            case 25804:
            case 25807:
            case 25840:
                ClearFavorStatuses(mutator);
                SetReadyBit(world, mutator, GarudaReadyBit, false);
                mutator.TryWriteCustomGaugeField(AttunementTypeSlot, (int)SummonerAttunement.Garuda);
                mutator.TryWriteCustomGaugeField(AttunementSlot, GarudaAttunementCap);
                if (world.PlayerLevel >= ElementalMasteryLevel)
                    mutator.ApplyPlayerStatus(GarudasFavorStatus, int.MaxValue);
                break;

            // 宝石耀 / 宝石辉消耗 1 档属性以太。
            case 25808 or 25811 or 25817 or 25823 or 25814 or 25827 or 25832:
            case 25810 or 25813 or 25819 or 25825 or 25816 or 25829 or 25834:
                ConsumeAttunement(world, mutator);
                break;

            case 25809 or 25812 or 25818 or 25824 or 25815 or 25828 or 25833:
                ConsumeAttunement(world, mutator);
                if (world.PlayerLevel >= ElementalMasteryLevel && id is 25824 or 25833)
                    mutator.ApplyPlayerStatus(TitansFavorStatus, int.MaxValue);
                break;

            // 能量吸收 / 能量抽取：填充 2 档以太超流。
            case 16508:
            case 16510:
                mutator.TryWriteCustomGaugeField(AetherflowSlot, AetherflowCap);
                break;

            // 溃烂爆发 / 坏死爆发 / 痛苦核爆：消耗 1 档以太超流。
            case 181:
            case 36990:
            case 3578:
                mutator.TryWriteCustomGaugeField(AetherflowSlot, Math.Max(0, ReadSlot(world, AetherflowSlot) - 1));
                break;

            // 醒梦：回蓝 3850。
            case 7562:
                mutator.ModifyMp(3850);
                break;
        }
    }

    private static void ClearFavorStatuses(ISimulatedWorldMutator mutator)
    {
        mutator.RemovePlayerStatus(IfritsFavorStatus);
        mutator.RemovePlayerStatus(GarudasFavorStatus);
        mutator.RemovePlayerStatus(TitansFavorStatus);
        mutator.RemovePlayerStatus(CrimsonStrikeReadyStatus);
    }

    private static void ConsumeAttunement(ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        var next = Math.Max(0, ReadSlot(world, AttunementSlot) - 1);
        mutator.TryWriteCustomGaugeField(AttunementSlot, next);
        if (next == 0)
            mutator.TryWriteCustomGaugeField(AttunementTypeSlot, 0);
    }

    private static void SetReadyBit(ISimulatedWorldView world, ISimulatedWorldMutator mutator, int bit, bool value)
    {
        var mask = ReadSlot(world, ReadyMaskSlot);
        var next = value ? (mask | bit) : (mask & ~bit);
        mutator.TryWriteCustomGaugeField(ReadyMaskSlot, next);
    }

    private static int ReadSlot(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static bool IsGcdAction(uint id) => id is
        163 or 172 or 3579 or 16511 or 25826 or 7426 or 25798 or 16230 or 173
        or 25800 or 3581 or 7427 or 25831 or 36992
        or 25820 or 25821 or 16514 or 16515 or 36994 or 36995
        or 25802 or 25805 or 25838 or 25803 or 25806 or 25839 or 25804 or 25807 or 25840
        or >= 25808 and <= 25819 or >= 25823 and <= 25825 or >= 25827 and <= 25829
        or >= 25832 and <= 25835 or 25837 or 25885;
}
