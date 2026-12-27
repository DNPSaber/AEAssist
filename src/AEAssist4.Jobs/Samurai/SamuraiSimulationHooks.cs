using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiGaugeModel;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist4.Jobs.Samurai;

/// <summary>结算武士雪月花闪、剑气、剑压、明镜止水/天道、燕回返与奥义斩浪/残心。</summary>
internal sealed class SamuraiSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint id, ISimulatedWorldView world)
    {
        var senCount = BitOperations.PopCount((uint)Read(world, SenSlot));
        var kenki = Read(world, KenkiSlot);
        var meditation = Read(world, MeditationSlot);
        var kaeshi = (SamuraiKaeshi)Read(world, KaeshiSlot);
        var hasTendo = world.PlayerLevel >= TendoLevel && world.HasPlayerStatus(TendoStatus);

        return id switch
        {
            7489 => senCount == 1, // Higanbana
            7488 => senCount == 2 && !hasTendo, // Tenka Goken
            7487 => senCount == 3 && !hasTendo, // Midare Setsugekka
            36965 => world.PlayerLevel >= TendoLevel && senCount == 2 && hasTendo, // Tendo Goken
            36966 => world.PlayerLevel >= TendoLevel && senCount == 3 && hasTendo, // Tendo Setsugekka
            16485 => world.PlayerLevel >= TsubameGaeshiLevel
                && world.HasPlayerStatus(KaeshiGokenReadyStatus),
            16486 => world.PlayerLevel >= TsubameGaeshiLevel
                && world.HasPlayerStatus(TsubameGaeshiReadyStatus),
            36967 => world.PlayerLevel >= TendoLevel
                && world.HasPlayerStatus(TendoKaeshiGokenReadyStatus),
            36968 => world.PlayerLevel >= TendoLevel
                && world.HasPlayerStatus(TendoKaeshiSetsugekkaReadyStatus),
            25781 => world.PlayerLevel >= OgiNamikiriLevel
                && world.HasPlayerStatus(OgiNamikiriReadyStatus) && kaeshi != SamuraiKaeshi.Namikiri,
            25782 => world.PlayerLevel >= OgiNamikiriLevel && kaeshi == SamuraiKaeshi.Namikiri,
            7490 or 7491 or 7496 or 16481 => kenki >= ShintenCost, // Shinten / Kyuten / Guren / Senei
            7492 or 7493 => kenki >= GyotenCost, // Gyoten / Yaten
            7495 => senCount > 0, // Hagakure
            7497 => !world.HasPlayerStatus(MeditateStatus), // Meditate (cannot re-channel while active)
            16487 => meditation >= MeditationCap, // Shoha
            36964 => world.PlayerLevel >= ZanshinLevel
                && kenki >= ZanshinCost && world.HasPlayerStatus(ZanshinReadyStatus),
            _ => null
        };
    }

    public int? AdjustPotency(uint id, int basePotency, ISimulatedWorldView world)
    {
        if (id == Enpi.CanonicalId && world.HasPlayerStatus(EnhancedEnpiStatus))
            return SamuraiActionTable.EnhancedEnpiPotency(world.PlayerLevel);

        if (!world.HasPlayerStatus(MeikyoShisuiStatus))
            return null;

        return id switch
        {
            7478 or 7479 => SamuraiActionTable.JinpuShifuComboPotency(world.PlayerLevel),
            7480 => SamuraiActionTable.YukikazeComboPotency(world.PlayerLevel),
            7481 or 7482 => SamuraiActionTable.GekkoKashaComboPotency(world.PlayerLevel),
            7484 or 7485 => 120,
            _ => null
        };
    }

    public void ApplyAfterAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        // 默想引导会被任意其他动作主动打断（真机：使用其他动作立即解除默想）；提前结束本次引导，不补发剩余跳点。
        if (id != Meditate.CanonicalId && world.HasPlayerStatus(MeditateStatus))
            mutator.RemovePlayerStatus(MeditateStatus);

        var hasMeikyo = world.HasPlayerStatus(MeikyoShisuiStatus);
        var kenkiEnabled = world.PlayerLevel >= KenkiMasteryLevel;

        switch (id)
        {
            case 7477 or GyofuId: // Hakaze / Gyofu
                if (kenkiEnabled)
                    AddClamped(world, mutator, KenkiSlot, 5);
                break;

            case 7478: // Jinpu
                ApplyBranchCombo(world, mutator, id, hasMeikyo, kenkiEnabled, FugetsuStatus, 5);
                break;

            case 7479: // Shifu
                ApplyBranchCombo(world, mutator, id, hasMeikyo, kenkiEnabled, FukaStatus, 5);
                break;

            case 7480: // Yukikaze
                ApplyFinisherCombo(world, mutator, id, hasMeikyo, kenkiEnabled, SamuraiSen.Setsu, 15, extraBuff: 0);
                break;

            case 7481: // Gekko
                ApplyFinisherCombo(world, mutator, id, hasMeikyo, kenkiEnabled, SamuraiSen.Getsu, 10,
                    extraBuff: hasMeikyo ? FugetsuStatus : 0u);
                break;

            case 7482: // Kasha
                ApplyFinisherCombo(world, mutator, id, hasMeikyo, kenkiEnabled, SamuraiSen.Ka, 10,
                    extraBuff: hasMeikyo ? FukaStatus : 0u);
                break;

            case 7483: // Fuga
                if (kenkiEnabled)
                    AddClamped(world, mutator, KenkiSlot, 5);
                break;

            case 25780: // Fuko
                if (kenkiEnabled)
                    AddClamped(world, mutator, KenkiSlot, 10);
                break;

            case 7484: // Mangetsu
                ApplyFinisherCombo(world, mutator, id, hasMeikyo, kenkiEnabled, SamuraiSen.Getsu, 10, extraBuff: FugetsuStatus);
                break;

            case 7485: // Oka
                ApplyFinisherCombo(world, mutator, id, hasMeikyo, kenkiEnabled, SamuraiSen.Ka, 10, extraBuff: FukaStatus);
                break;

            case 7486: // Enpi
                if (world.HasPlayerStatus(EnhancedEnpiStatus))
                    mutator.RemovePlayerStatus(EnhancedEnpiStatus);
                if (kenkiEnabled)
                    AddClamped(world, mutator, KenkiSlot, 10);
                break;

            case 7489: // Higanbana
                mutator.TryWriteCustomGaugeField(SenSlot, (byte)SamuraiSen.None);
                GrantMeditation(world, mutator);
                break;

            case 7488: // Tenka Goken
                ApplyIaijutsuWithKaeshi(world, mutator, KaeshiGokenReadyStatus, consumesTendo: false);
                break;

            case 7487: // Midare Setsugekka
                ApplyIaijutsuWithKaeshi(world, mutator, TsubameGaeshiReadyStatus, consumesTendo: false);
                break;

            case 36965: // Tendo Goken
                ApplyIaijutsuWithKaeshi(world, mutator, TendoKaeshiGokenReadyStatus, consumesTendo: true);
                break;

            case 36966: // Tendo Setsugekka
                ApplyIaijutsuWithKaeshi(world, mutator, TendoKaeshiSetsugekkaReadyStatus, consumesTendo: true);
                break;

            case 16485: // Kaeshi: Goken
                ClearKaeshi(mutator, KaeshiGokenReadyStatus);
                break;

            case 16486: // Kaeshi: Setsugekka
                ClearKaeshi(mutator, TsubameGaeshiReadyStatus);
                break;

            case 36967: // Tendo Kaeshi Goken
                ClearKaeshi(mutator, TendoKaeshiGokenReadyStatus);
                break;

            case 36968: // Tendo Kaeshi Setsugekka
                ClearKaeshi(mutator, TendoKaeshiSetsugekkaReadyStatus);
                break;

            case 25781: // Ogi Namikiri
                mutator.RemovePlayerStatus(OgiNamikiriReadyStatus);
                mutator.TryWriteCustomGaugeField(KaeshiSlot, (byte)SamuraiKaeshi.Namikiri);
                GrantMeditation(world, mutator);
                break;

            case 25782: // Kaeshi: Namikiri
                mutator.TryWriteCustomGaugeField(KaeshiSlot, (byte)SamuraiKaeshi.None);
                break;

            case 7490 or 7491 or 7496 or 16481: // Shinten / Kyuten / Guren / Senei
                AddClamped(world, mutator, KenkiSlot, -ShintenCost);
                break;

            case 7492 or 7493: // Gyoten / Yaten
                AddClamped(world, mutator, KenkiSlot, -GyotenCost);
                break;

            case 7495: // Hagakure
            {
                var senCount = BitOperations.PopCount((uint)Read(world, SenSlot));
                mutator.TryWriteCustomGaugeField(SenSlot, (byte)SamuraiSen.None);
                AddClamped(world, mutator, KenkiSlot, senCount * HagakureKenkiPerSen);
                break;
            }

            case 7499: // Meikyo Shisui
                mutator.ApplyPlayerStatus(MeikyoShisuiStatus, MeikyoDurationMs, stacks: 3);
                if (world.PlayerLevel >= TendoLevel)
                    mutator.ApplyPlayerStatus(TendoStatus, ReadyStatusDurationMs);
                break;

            case 16482: // Ikishoten
                AddClamped(world, mutator, KenkiSlot, IkishotenKenkiGain);
                if (world.PlayerLevel >= OgiNamikiriLevel)
                    mutator.ApplyPlayerStatus(OgiNamikiriReadyStatus, ReadyStatusDurationMs);
                if (world.PlayerLevel >= ZanshinLevel)
                    mutator.ApplyPlayerStatus(ZanshinReadyStatus, ReadyStatusDurationMs);
                break;

            case 16487: // Shoha
                mutator.TryWriteCustomGaugeField(MeditationSlot, 0);
                break;

            case 36964: // Zanshin
                AddClamped(world, mutator, KenkiSlot, -ZanshinCost);
                mutator.RemovePlayerStatus(ZanshinReadyStatus);
                break;
        }
    }

    private static void ApplyBranchCombo(
        ISimulatedWorldView world,
        ISimulatedWorldMutator mutator,
        uint actionId,
        bool hasMeikyo,
        bool kenkiEnabled,
        uint buffStatus,
        int kenkiGain)
    {
        var comboSucceeded = world.LastActionMatchedCombo;
        if (hasMeikyo)
            mutator.RemovePlayerStatus(MeikyoShisuiStatus, singleStack: true);

        if (!comboSucceeded && !hasMeikyo)
            return;

        mutator.ApplyPlayerStatus(buffStatus, BuffDurationMs);
        if (kenkiEnabled)
            AddClamped(world, mutator, KenkiSlot, kenkiGain);
    }

    private static void ApplyFinisherCombo(
        ISimulatedWorldView world,
        ISimulatedWorldMutator mutator,
        uint actionId,
        bool hasMeikyo,
        bool kenkiEnabled,
        SamuraiSen grantedSen,
        int kenkiGain,
        uint extraBuff)
    {
        var comboSucceeded = world.LastActionMatchedCombo;
        if (hasMeikyo)
            mutator.RemovePlayerStatus(MeikyoShisuiStatus, singleStack: true);

        if (!comboSucceeded && !hasMeikyo)
            return;

        var sen = (SamuraiSen)Read(world, SenSlot) | grantedSen;
        mutator.TryWriteCustomGaugeField(SenSlot, (byte)sen);
        if (kenkiEnabled)
            AddClamped(world, mutator, KenkiSlot, kenkiGain);
        if (extraBuff != 0)
            mutator.ApplyPlayerStatus(extraBuff, BuffDurationMs);
    }

    private static void ApplyIaijutsuWithKaeshi(
        ISimulatedWorldView world,
        ISimulatedWorldMutator mutator,
        uint kaeshiReadyStatus,
        bool consumesTendo)
    {
        mutator.TryWriteCustomGaugeField(SenSlot, (byte)SamuraiSen.None);
        if (consumesTendo)
            mutator.RemovePlayerStatus(TendoStatus);
        GrantMeditation(world, mutator);
        if (world.PlayerLevel < TsubameGaeshiLevel)
            return;

        // 7.x 实机：常规/天道居合术不写 SAMGauge.Kaeshi（仅奥义斩浪写 Namikiri），燕回返仅由预备状态驱动。
        mutator.RemovePlayerStatus(KaeshiGokenReadyStatus);
        mutator.RemovePlayerStatus(TsubameGaeshiReadyStatus);
        mutator.RemovePlayerStatus(TendoKaeshiGokenReadyStatus);
        mutator.RemovePlayerStatus(TendoKaeshiSetsugekkaReadyStatus);
        mutator.ApplyPlayerStatus(kaeshiReadyStatus, ReadyStatusDurationMs);
    }

    private static void ClearKaeshi(ISimulatedWorldMutator mutator, uint readyStatus) =>
        mutator.RemovePlayerStatus(readyStatus);

    private static void GrantMeditation(ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        if (world.PlayerLevel >= ShohaLevel)
            AddClamped(world, mutator, MeditationSlot, 1);
    }

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static void AddClamped(ISimulatedWorldView world, ISimulatedWorldMutator mutator, byte slot, int delta) =>
        mutator.TryWriteCustomGaugeField(slot, Math.Clamp(Read(world, slot) + delta, 0, Fields[slot].MaxValue));
}
