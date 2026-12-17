using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Monk.MonkGaugeModel;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist4.Jobs.Monk;

/// <summary>结算武僧身形、震脚兽形查克拉、命轮必杀技、三系功力、斗气与疾风迅雷复唱倍率。</summary>
internal sealed class MonkSimulationHooks : IJobSimulationHooks
{
    public bool IsGuaranteedCriticalHit(uint actionId, ISimulatedWorldView world) =>
        actionId is BootshineId or LeapingOpoId or ShadowOfTheDestroyerId
        && HasFormOrWildcard(world, OpoOpoFormStatus);

    public bool? EvaluateCondition(uint actionId, ISimulatedWorldView world)
    {
        return actionId switch
        {
            // 盗龙身形技能：须处于盗龙身形、无相身形或震脚中
            TrueStrikeId or RisingRaptorId or TwinSnakesId or FourPointFuryId =>
                HasFormOrWildcard(world, RaptorFormStatus),

            // 猛豹身形技能：须处于猛豹身形、无相身形或震脚中
            SnapPunchId or PouncingCoeurlId or DemolishId or RockbreakerId =>
                HasFormOrWildcard(world, CoeurlFormStatus),

            // 震脚须在战斗中且未持有未消耗的兽形查克拉、未处于震脚状态时方可开启
            PerfectBalanceId =>
                world.InCombat && !world.HasPlayerStatus(PerfectBalanceStatus) && !HasAnyBeastChakra(world),

            // 斗气消耗技：战斗中且斗气 >= 5
            SteelPeakId or ForbiddenChakraId or HowlingFistId or EnlightenmentId =>
                world.InCombat && Read(world, ChakraSlot) >= ChakraCost,

            // 铁山斗气/空鸣斗气/阴阳斗气/万象斗气：无论是否处于义结金兰中，斗气满 5 档后即切换为消耗技，仅 < 5 档可用
            SteeledMeditationId or InspiritedMeditationId or ForbiddenMeditationId or EnlightenedMeditationId =>
                Read(world, ChakraSlot) < ChakraCap,

            // 必杀技分支校验：须集齐 3 枚兽形查克拉且命中对应命轮条件
            ElixirFieldId or ElixirBurstId => IsBlitzReady(world) && !HasBothNadi(world) && IsAllSameBeastChakra(world),
            FlintStrikeId or RisingPhoenixId => IsBlitzReady(world) && !HasBothNadi(world) && IsAllDistinctBeastChakra(world),
            CelestialRevolutionId => IsBlitzReady(world) && !HasBothNadi(world)
                && !IsAllSameBeastChakra(world) && !IsAllDistinctBeastChakra(world),
            TornadoKickId or PhantomRushId => IsBlitzReady(world) && HasBothNadi(world),

            _ => null
        };
    }

    public int? AdjustPotency(uint actionId, int basePotency, ISimulatedWorldView world)
    {
        return actionId switch
        {
            BootshineId or LeapingOpoId when Read(world, OpoOpoFurySlot) > 0 =>
                basePotency + FuryOpoRaptorBonusPotency,
            TrueStrikeId or RisingRaptorId when Read(world, RaptorFurySlot) > 0 =>
                basePotency + FuryOpoRaptorBonusPotency,
            SnapPunchId or PouncingCoeurlId when Read(world, CoeurlFurySlot) > 0 =>
                basePotency + FuryCoeurlBonusPotency,
            ArmOfTheDestroyerId when HasFormOrWildcard(world, OpoOpoFormStatus) =>
                basePotency + 10,
            SixSidedStarId =>
                basePotency + Read(world, ChakraSlot) * SixSidedStarBonusPerChakra,
            _ => null
        };
    }

    public int? AdjustRecastMs(uint actionId, int baseRecastMs, ISimulatedWorldView world)
    {
        if (!IsWeaponskill(actionId))
            return null;

        var multiplier = world.PlayerLevel switch
        {
            >= 76 => 80,
            >= 40 => 85,
            >= 20 => 90,
            _ => 95
        };
        // 对齐 0.01s（10ms）向下截断档位（如 959 技速 2437 * 80 / 100 = 1949 -> 1940ms）。
        return (baseRecastMs * multiplier / 100) / 10 * 10;
    }

    public void ApplyAfterAction(uint actionId, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        switch (actionId)
        {
            case SteeledMeditationId or InspiritedMeditationId or ForbiddenMeditationId or EnlightenedMeditationId:
                var current = Read(world, ChakraSlot);
                if (current < ChakraCap)
                    mutator.TryWriteCustomGaugeField(ChakraSlot, world.InCombat ? Math.Min(current + 1, ChakraCap) : ChakraCap);
                return;

            case SteelPeakId or ForbiddenChakraId or HowlingFistId or EnlightenmentId:
                AddGauge(world, mutator, ChakraSlot, -ChakraCost);
                return;

            case SixSidedStarId:
                mutator.TryWriteCustomGaugeField(ChakraSlot, 0);
                return;

            case FormShiftId:
                ClearForms(mutator);
                mutator.ApplyPlayerStatus(FormlessFistStatus, FormDurationMs);
                return;

            case PerfectBalanceId:
                ClearForms(mutator);
                return;

            case FiresReplyId:
                ClearForms(mutator);
                mutator.ApplyPlayerStatus(FormlessFistStatus, FormDurationMs);
                GrantChakraFromGcd(actionId, world, mutator);
                return;

            case WindsReplyId:
                GrantChakraFromGcd(actionId, world, mutator);
                return;

            case ElixirFieldId or ElixirBurstId:
                ConsumeBlitzAndGrantFormless(mutator);
                OpenLunarNadi(world, mutator);
                GrantChakraFromGcd(actionId, world, mutator);
                return;

            case FlintStrikeId or RisingPhoenixId:
                ConsumeBlitzAndGrantFormless(mutator);
                OpenSolarNadi(world, mutator);
                GrantChakraFromGcd(actionId, world, mutator);
                return;

            case CelestialRevolutionId:
                ConsumeBlitzAndGrantFormless(mutator);
                if (((MonkNadi)(Read(world, NadiSlot) & 0x3) & MonkNadi.Lunar) != 0)
                    OpenSolarNadi(world, mutator);
                else
                    OpenLunarNadi(world, mutator);
                GrantChakraFromGcd(actionId, world, mutator);
                return;

            case TornadoKickId or PhantomRushId:
                ConsumeBlitzAndGrantFormless(mutator);
                mutator.TryWriteCustomGaugeField(NadiSlot, (int)MonkNadi.None);
                GrantChakraFromGcd(actionId, world, mutator);
                return;
        }

        if (!TryGetFormKind(actionId, out var formKind, out var nextFormStatus))
            return;

        var inPerfectBalance = world.HasPlayerStatus(PerfectBalanceStatus);
        var inOpoBonus = world.HasPlayerStatus(OpoOpoFormStatus)
            || world.HasPlayerStatus(FormlessFistStatus)
            || inPerfectBalance;

        // 结算功力：双龙脚/双掌打/破碎拳在对应身形或无相/震脚下积攒功力；基础连击/正拳/崩拳消耗功力。
        ApplyFuryEffects(actionId, formKind, world, mutator, inOpoBonus);

        // 结算暴击/团辅斗气。
        GrantChakraFromGcd(actionId, world, mutator);

        if (inPerfectBalance)
        {
            mutator.RemovePlayerStatus(PerfectBalanceStatus, singleStack: true);
            ClearForms(mutator);
            PushBeastChakra(world, mutator, formKind);
        }
        else
        {
            ClearForms(mutator);
            mutator.ApplyPlayerStatus(nextFormStatus, FormDurationMs);
        }
    }

    private static void ApplyFuryEffects(
        uint actionId,
        MonkBeastChakra formKind,
        ISimulatedWorldView world,
        ISimulatedWorldMutator mutator,
        bool inOpoBonus)
    {
        switch (actionId)
        {
            case DragonKickId:
                if (inOpoBonus)
                    mutator.TryWriteCustomGaugeField(OpoOpoFurySlot, OpoOpoFuryCap);
                break;

            case BootshineId or LeapingOpoId:
                if (Read(world, OpoOpoFurySlot) > 0)
                    AddGauge(world, mutator, OpoOpoFurySlot, -1);
                break;

            case TwinSnakesId:
                if (HasFormOrWildcard(world, RaptorFormStatus))
                    mutator.TryWriteCustomGaugeField(RaptorFurySlot, RaptorFuryCap);
                break;

            case TrueStrikeId or RisingRaptorId:
                if (Read(world, RaptorFurySlot) > 0)
                    AddGauge(world, mutator, RaptorFurySlot, -1);
                break;

            case DemolishId:
                if (HasFormOrWildcard(world, CoeurlFormStatus))
                    mutator.TryWriteCustomGaugeField(CoeurlFurySlot, CoeurlFuryCap);
                break;

            case SnapPunchId or PouncingCoeurlId:
                if (Read(world, CoeurlFurySlot) > 0)
                    AddGauge(world, mutator, CoeurlFurySlot, -1);
                break;

            default:
                _ = formKind;
                break;
        }
    }

    private static void GrantChakraFromGcd(
        uint actionId,
        ISimulatedWorldView world,
        ISimulatedWorldMutator mutator)
    {
        if (world.PlayerLevel < SteelPeakLevel)
            return;

        var gain = 0;

        // 斗气之魂 / 斗气之魂II：战技暴击后独立开脉（74 级起 100%，38~73 级 80%）。
        if (world.PlayerLevel >= DeepMeditationLevel
            && world.LastActionDealtCriticalHit
            && (world.PlayerLevel >= DeepMeditationIILevel || ((world.NowMs / 100) + actionId) % 5 != 0))
        {
            gain += 1;
        }

        // 义结金兰（冥想）：自身战技开脉（88 级起 100%，70~87 级 20%）与保守简化队友触发独立结算。
        if (world.HasPlayerStatus(MeditativeBrotherhoodStatus))
        {
            if (world.PlayerLevel >= EnhancedBrotherhoodLevel || ((world.NowMs / 100) + actionId + 1) % 5 == 0)
                gain += 1;
            if ((world.NowMs / 2_000) % 2 == 0)
                gain += 1;
        }

        if (gain > 0)
        {
            var cap = CurrentChakraCap(world);
            var current = Read(world, ChakraSlot);
            if (current < cap)
                mutator.TryWriteCustomGaugeField(ChakraSlot, Math.Min(current + gain, cap));
        }
    }

    private static void PushBeastChakra(ISimulatedWorldView world, ISimulatedWorldMutator mutator, MonkBeastChakra chakra)
    {
        var c1 = (MonkBeastChakra)Read(world, BeastChakra1Slot);
        var c2 = (MonkBeastChakra)Read(world, BeastChakra2Slot);
        var c3 = (MonkBeastChakra)Read(world, BeastChakra3Slot);

        if (c1 == MonkBeastChakra.None)
        {
            mutator.TryWriteCustomGaugeField(BeastChakra1Slot, (int)chakra);
        }
        else if (c2 == MonkBeastChakra.None)
        {
            mutator.TryWriteCustomGaugeField(BeastChakra2Slot, (int)chakra);
        }
        else if (c3 == MonkBeastChakra.None)
        {
            mutator.TryWriteCustomGaugeField(BeastChakra3Slot, (int)chakra);
            mutator.TryWriteCustomGaugeField(BlitzRemainingMsSlot, BlitzDurationMs);
        }
    }

    private static void ConsumeBlitzAndGrantFormless(ISimulatedWorldMutator mutator)
    {
        mutator.TryWriteCustomGaugeField(BeastChakra1Slot, (int)MonkBeastChakra.None);
        mutator.TryWriteCustomGaugeField(BeastChakra2Slot, (int)MonkBeastChakra.None);
        mutator.TryWriteCustomGaugeField(BeastChakra3Slot, (int)MonkBeastChakra.None);
        mutator.TryWriteCustomGaugeField(BlitzRemainingMsSlot, 0);
        ClearForms(mutator);
        mutator.ApplyPlayerStatus(FormlessFistStatus, FormDurationMs);
    }

    private static void OpenLunarNadi(ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        var current = (MonkNadi)(Read(world, NadiSlot) & 0x3);
        var next = (current & MonkNadi.Solar) != 0 ? MonkNadi.Both : MonkNadi.Lunar;
        mutator.TryWriteCustomGaugeField(NadiSlot, (int)next);
    }

    private static void OpenSolarNadi(ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        var current = (MonkNadi)(Read(world, NadiSlot) & 0x3);
        var next = (current & MonkNadi.Lunar) != 0 ? MonkNadi.Both : MonkNadi.Solar;
        mutator.TryWriteCustomGaugeField(NadiSlot, (int)next);
    }

    private static void ClearForms(ISimulatedWorldMutator mutator)
    {
        mutator.RemovePlayerStatus(OpoOpoFormStatus);
        mutator.RemovePlayerStatus(RaptorFormStatus);
        mutator.RemovePlayerStatus(CoeurlFormStatus);
        mutator.RemovePlayerStatus(FormlessFistStatus);
    }

    private static bool HasFormOrWildcard(ISimulatedWorldView world, uint requiredFormStatus) =>
        world.HasPlayerStatus(requiredFormStatus)
        || world.HasPlayerStatus(FormlessFistStatus)
        || world.HasPlayerStatus(PerfectBalanceStatus);

    private static int CurrentChakraCap(ISimulatedWorldView world) =>
        world.HasPlayerStatus(MeditativeBrotherhoodStatus) ? BrotherhoodChakraCap : ChakraCap;

    private static bool HasBothNadi(ISimulatedWorldView world) =>
        ((MonkNadi)(Read(world, NadiSlot) & 0x3) & MonkNadi.Both) == MonkNadi.Both;

    private static bool HasAnyBeastChakra(ISimulatedWorldView world) =>
        Read(world, BeastChakra1Slot) != 0
        || Read(world, BeastChakra2Slot) != 0
        || Read(world, BeastChakra3Slot) != 0;

    private static bool HasAllThreeBeastChakras(ISimulatedWorldView world) =>
        Read(world, BeastChakra1Slot) != 0
        && Read(world, BeastChakra2Slot) != 0
        && Read(world, BeastChakra3Slot) != 0;

    private static bool IsBlitzReady(ISimulatedWorldView world) =>
        HasAllThreeBeastChakras(world) && Read(world, BlitzRemainingMsSlot) > 0;

    private static bool IsAllSameBeastChakra(ISimulatedWorldView world)
    {
        var c1 = Read(world, BeastChakra1Slot);
        var c2 = Read(world, BeastChakra2Slot);
        var c3 = Read(world, BeastChakra3Slot);
        return c1 != 0 && c1 == c2 && c2 == c3;
    }

    private static bool IsAllDistinctBeastChakra(ISimulatedWorldView world)
    {
        var c1 = Read(world, BeastChakra1Slot);
        var c2 = Read(world, BeastChakra2Slot);
        var c3 = Read(world, BeastChakra3Slot);
        return c1 != 0 && c2 != 0 && c3 != 0 && c1 != c2 && c2 != c3 && c1 != c3;
    }

    private static bool TryGetFormKind(uint actionId, out MonkBeastChakra kind, out uint nextFormStatus)
    {
        switch (actionId)
        {
            case BootshineId or LeapingOpoId or DragonKickId or ArmOfTheDestroyerId or ShadowOfTheDestroyerId:
                kind = MonkBeastChakra.OpoOpo;
                nextFormStatus = RaptorFormStatus;
                return true;

            case TrueStrikeId or RisingRaptorId or TwinSnakesId or FourPointFuryId:
                kind = MonkBeastChakra.Raptor;
                nextFormStatus = CoeurlFormStatus;
                return true;

            case SnapPunchId or PouncingCoeurlId or DemolishId or RockbreakerId:
                kind = MonkBeastChakra.Coeurl;
                nextFormStatus = OpoOpoFormStatus;
                return true;

            default:
                kind = MonkBeastChakra.None;
                nextFormStatus = 0;
                return false;
        }
    }

    private static bool IsWeaponskill(uint actionId) => actionId is
        BootshineId or LeapingOpoId or TrueStrikeId or RisingRaptorId or SnapPunchId or PouncingCoeurlId
        or DragonKickId or TwinSnakesId or DemolishId or SixSidedStarId
        or ArmOfTheDestroyerId or ShadowOfTheDestroyerId or FourPointFuryId or RockbreakerId
        or FormShiftId or ElixirFieldId or ElixirBurstId or FlintStrikeId or RisingPhoenixId
        or CelestialRevolutionId or TornadoKickId or PhantomRushId or WindsReplyId or FiresReplyId;

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static void AddGauge(ISimulatedWorldView world, ISimulatedWorldMutator mutator, byte slot, int delta) =>
        mutator.TryWriteCustomGaugeField(slot, Math.Clamp(Read(world, slot) + delta, Fields[slot].MinValue, Fields[slot].MaxValue));
}
