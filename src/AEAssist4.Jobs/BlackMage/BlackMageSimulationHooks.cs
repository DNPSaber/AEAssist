using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageGaugeModel;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist4.Jobs.BlackMage;

/// <summary>结算星极火/灵极冰属性倍率与魔力、星极魂、灵极心、通晓、云砧、火苗及三连咏唱。</summary>
internal sealed class BlackMageSimulationHooks : IJobSimulationHooks
{
    private const byte AspectMasteryIILevel = 20;

    public bool? EvaluateCondition(uint id, ISimulatedWorldView world)
    {
        var af = Read(world, AstralFireSlot);
        var ui = Read(world, UmbralIceSlot);
        var uh = Read(world, UmbralHeartsSlot);
        var inAf = af > 0;
        var inUi = ui > 0;
        var hasFirestarter = world.HasPlayerStatus(FirestarterStatus);
        var mp = world.PlayerMp;

        if (id == Transpose.CanonicalId)
            return inAf || inUi;
        if (IsThunderSpell(id))
            return world.HasPlayerStatus(ThunderheadStatus);
        if (id == Manafont.CanonicalId)
            return inAf;
        if (id == UmbralSoul.CanonicalId || id == Freeze.CanonicalId || id == BlizzardIV.CanonicalId)
            return inUi;
        if (id == Flare.CanonicalId || id == FireIV.CanonicalId || id == Despair.CanonicalId)
            return inAf && mp >= RequiredMp(id, af, ui, uh, hasFirestarter);
        if (id == LeyLines.CanonicalId)
            return !world.HasPlayerStatus(LeyLinesStatus);
        if (id == BetweenTheLines.CanonicalId || id == Retrace.CanonicalId)
            return world.HasPlayerStatus(LeyLinesStatus);
        if (id == Foul.CanonicalId || id == Xenoglossy.CanonicalId)
            return Read(world, PolyglotSlot) > 0;
        if (id == Amplifier.CanonicalId)
            return inAf || inUi;
        if (id == Paradox.CanonicalId)
            return Read(world, ParadoxSlot) > 0 && mp >= RequiredMp(id, af, ui, uh, hasFirestarter);
        if (id == FlareStar.CanonicalId)
            return inAf && Read(world, AstralSoulSlot) >= AstralSoulCap;
        if (id == Fire.CanonicalId || id == FireII.CanonicalId || id == HighFireII.CanonicalId || id == FireIII.CanonicalId
            || id == Blizzard.CanonicalId || id == BlizzardII.CanonicalId || id == HighBlizzardII.CanonicalId || id == BlizzardIII.CanonicalId
            || id == Scathe.CanonicalId)
        {
            return mp >= RequiredMp(id, af, ui, uh, hasFirestarter);
        }

        return null;
    }

    public long? AdjustCastMs(uint id, long castMs, ISimulatedWorldView world)
    {
        if (castMs <= 0)
            return null;
        if (id == FireIII.CanonicalId && world.HasPlayerStatus(FirestarterStatus))
            return 0;
        if (world.HasPlayerStatus(TriplecastStatus) || world.HasPlayerStatus(SwiftcastStatus))
            return 0;
        if (IsIceSpell(id) && Read(world, AstralFireSlot) == ElementStackCap)
            return Math.Max(1, castMs / 2);
        if (IsFireSpell(id) && Read(world, UmbralIceSlot) == ElementStackCap)
            return Math.Max(1, castMs / 2);
        return null;
    }

    public bool AllowPassiveMpRegen(ISimulatedWorldView world) =>
        Read(world, AstralFireSlot) == 0 && Read(world, UmbralIceSlot) == 0;

    public int? AdjustPotency(uint id, int basePotency, ISimulatedWorldView world)
    {
        if (basePotency <= 0)
            return null;

        var af = Read(world, AstralFireSlot);
        var ui = Read(world, UmbralIceSlot);
        var elemental = 1f;
        if (IsFireSpell(id))
        {
            elemental = af switch
            {
                1 => 1.4f,
                2 => 1.6f,
                3 => 1.8f,
                _ => ui switch { 1 => 0.9f, 2 => 0.8f, 3 => 0.7f, _ => 1f }
            };
        }
        else if (IsIceSpell(id))
        {
            elemental = af switch { 1 => 0.9f, 2 => 0.8f, 3 => 0.7f, _ => 1f };
        }

        var enochian = af > 0 || ui > 0 ? EnochianMultiplierForLevel(world.PlayerLevel) : 1f;
        return (int)MathF.Round(basePotency * elemental * enochian);
    }

    public void ApplyAfterAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        var af = Read(world, AstralFireSlot);
        var ui = Read(world, UmbralIceSlot);
        var uh = Read(world, UmbralHeartsSlot);
        var asoul = Read(world, AstralSoulSlot);
        var poly = Read(world, PolyglotSlot);
        var level = world.PlayerLevel;
        var elementCap = level >= BlizzardIIILevel ? ElementStackCap : level >= AspectMasteryIILevel ? 2 : 1;
        var maxPoly = MaxPolyglotForLevel(level);
        var hadFirestarter = world.HasPlayerStatus(FirestarterStatus);

        if (id == FireIII.CanonicalId && hadFirestarter)
        {
            mutator.RemovePlayerStatus(FirestarterStatus);
        }
        else if (HasBaseCastTime(id, level))
        {
            if (world.HasPlayerStatus(TriplecastStatus))
                mutator.RemovePlayerStatus(TriplecastStatus, singleStack: true);
            else if (world.HasPlayerStatus(SwiftcastStatus))
                mutator.RemovePlayerStatus(SwiftcastStatus);
        }

        if (id == Fire.CanonicalId || (id == FireII.CanonicalId && level < FireIIILevel))
        {
            if (ui > 0)
            {
                SetElement(mutator, af: 0, ui: 0);
            }
            else
            {
                mutator.ModifyMp(-(long)RequiredMp(id, af, ui, uh, hadFirestarter));
                if (af > 0 && uh > 0)
                    mutator.TryWriteCustomGaugeField(UmbralHeartsSlot, uh - 1);
                if (af == 0)
                    mutator.ApplyPlayerStatus(ThunderheadStatus, StatusDurationForeverMs);
                SetElement(mutator, af: Math.Min(elementCap, af + 1), ui: 0);
            }
        }
        else if (id == FireII.CanonicalId || id == HighFireII.CanonicalId)
        {
            if (ui > 0)
            {
                if (ui == ElementStackCap && uh >= UmbralHeartCap && level >= ParadoxLevel)
                    mutator.TryWriteCustomGaugeField(ParadoxSlot, 1);
                mutator.ApplyPlayerStatus(ThunderheadStatus, StatusDurationForeverMs);
                SetElement(mutator, af: ElementStackCap, ui: 0);
            }
            else if (af > 0)
            {
                if (uh > 0)
                {
                    mutator.TryWriteCustomGaugeField(UmbralHeartsSlot, uh - 1);
                    mutator.ModifyMp(-(long)FireIIMpCost);
                }
                else
                {
                    mutator.ModifyMp(-(long)FireIIMpCost * 2);
                }
                SetElement(mutator, af: ElementStackCap, ui: 0);
            }
            else
            {
                mutator.ModifyMp(-(long)FireIIMpCost);
                mutator.ApplyPlayerStatus(ThunderheadStatus, StatusDurationForeverMs);
                SetElement(mutator, af: ElementStackCap, ui: 0);
            }
        }
        else if (id == FireIII.CanonicalId)
        {
            if (ui > 0)
            {
                if (ui == ElementStackCap && uh >= UmbralHeartCap && level >= ParadoxLevel)
                    mutator.TryWriteCustomGaugeField(ParadoxSlot, 1);
                mutator.ApplyPlayerStatus(ThunderheadStatus, StatusDurationForeverMs);
                SetElement(mutator, af: ElementStackCap, ui: 0);
            }
            else if (af > 0)
            {
                if (!hadFirestarter)
                {
                    if (uh > 0)
                    {
                        mutator.TryWriteCustomGaugeField(UmbralHeartsSlot, uh - 1);
                        mutator.ModifyMp(-(long)FireIIIMpCost);
                    }
                    else
                    {
                        mutator.ModifyMp(-(long)FireIIIMpCost * 2);
                    }
                }
                SetElement(mutator, af: ElementStackCap, ui: 0);
            }
            else
            {
                if (world.InCombat && !hadFirestarter)
                    mutator.ModifyMp(-(long)FireIIIMpCost);
                mutator.ApplyPlayerStatus(ThunderheadStatus, StatusDurationForeverMs);
                SetElement(mutator, af: ElementStackCap, ui: 0);
            }
        }
        else if (id == FireIV.CanonicalId)
        {
            if (uh > 0)
            {
                mutator.TryWriteCustomGaugeField(UmbralHeartsSlot, uh - 1);
                mutator.ModifyMp(-(long)FireIVMpCost);
            }
            else
            {
                mutator.ModifyMp(-(long)FireIVMpCost * 2);
            }
            if (level >= FlareStarLevel)
                mutator.TryWriteCustomGaugeField(AstralSoulSlot, Math.Min(AstralSoulCap, asoul + 1));
        }
        else if (id == Despair.CanonicalId)
        {
            mutator.ModifyMp(-(long)MaxMp);
            SetElement(mutator, af: ElementStackCap, ui: 0);
        }
        else if (id == Flare.CanonicalId)
        {
            if (uh > 0)
            {
                mutator.TryWriteCustomGaugeField(UmbralHeartsSlot, 0);
                // 动作表已扣除 FlareMinMp。实测有心时保留施放前 MP 的 34%，余量向下取整。
                var mpAfterBaseCost = (long)world.PlayerMp;
                var remainingMp = (mpAfterBaseCost + FlareMinMp) * 34 / 100;
                mutator.ModifyMp(remainingMp - mpAfterBaseCost);
            }
            else
            {
                mutator.ModifyMp(-(long)MaxMp);
            }
            SetElement(mutator, af: ElementStackCap, ui: 0);
            if (level >= FlareStarLevel)
                mutator.TryWriteCustomGaugeField(AstralSoulSlot, Math.Min(AstralSoulCap, asoul + 3));
        }
        else if (id == FlareStar.CanonicalId)
        {
            mutator.TryWriteCustomGaugeField(AstralSoulSlot, 0);
        }
        else if (id == Blizzard.CanonicalId || (id == BlizzardII.CanonicalId && level < BlizzardIIILevel))
        {
            if (af > 0)
            {
                SetElement(mutator, af: 0, ui: 0);
            }
            else if (ui > 0)
            {
                mutator.ModifyMp(MpForUmbralIce(ui));
                SetElement(mutator, af: 0, ui: Math.Min(elementCap, ui + 1));
            }
            else
            {
                mutator.ModifyMp(-(long)RequiredMp(id, af, ui, uh, hadFirestarter));
                mutator.ApplyPlayerStatus(ThunderheadStatus, StatusDurationForeverMs);
                SetElement(mutator, af: 0, ui: 1);
            }
        }
        else if (id == BlizzardII.CanonicalId || id == HighBlizzardII.CanonicalId || id == BlizzardIII.CanonicalId)
        {
            if (af > 0)
            {
                if (af == ElementStackCap && level >= ParadoxLevel)
                    mutator.TryWriteCustomGaugeField(ParadoxSlot, 1);
                mutator.ApplyPlayerStatus(ThunderheadStatus, StatusDurationForeverMs);
                SetElement(mutator, af: 0, ui: ElementStackCap);
            }
            else if (ui > 0)
            {
                mutator.ModifyMp(MpForUmbralIce(ui));
                SetElement(mutator, af: 0, ui: ElementStackCap);
            }
            else
            {
                if (world.InCombat)
                    mutator.ModifyMp(-(long)RequiredMp(id, af, ui, uh, hadFirestarter));
                mutator.ApplyPlayerStatus(ThunderheadStatus, StatusDurationForeverMs);
                SetElement(mutator, af: 0, ui: ElementStackCap);
            }
        }
        else if (id == BlizzardIV.CanonicalId || id == Freeze.CanonicalId)
        {
            mutator.ModifyMp(MpForUmbralIce(ui));
            if (level >= BlizzardIVLevel)
                mutator.TryWriteCustomGaugeField(UmbralHeartsSlot, UmbralHeartCap);
        }
        else if (id == UmbralSoul.CanonicalId)
        {
            var nextUi = Math.Min(ElementStackCap, ui + 1);
            SetElement(mutator, af: 0, ui: nextUi);
            if (level >= BlizzardIVLevel)
                mutator.TryWriteCustomGaugeField(UmbralHeartsSlot, Math.Min(UmbralHeartCap, uh + 1));
            mutator.ModifyMp(MpForUmbralIce(nextUi));
        }
        else if (id == Paradox.CanonicalId)
        {
            mutator.TryWriteCustomGaugeField(ParadoxSlot, 0);
            if (af > 0)
            {
                mutator.ModifyMp(-(long)ParadoxAfMpCost);
                mutator.ApplyPlayerStatus(FirestarterStatus, StatusDurationForeverMs);
            }
        }
        else if (id == Transpose.CanonicalId)
        {
            if (af > 0)
            {
                if (af == ElementStackCap && level >= ParadoxLevel)
                    mutator.TryWriteCustomGaugeField(ParadoxSlot, 1);
                mutator.ApplyPlayerStatus(ThunderheadStatus, StatusDurationForeverMs);
                SetElement(mutator, af: 0, ui: 1);
            }
            else if (ui > 0)
            {
                if (ui == ElementStackCap && uh >= UmbralHeartCap && level >= ParadoxLevel)
                    mutator.TryWriteCustomGaugeField(ParadoxSlot, 1);
                mutator.ApplyPlayerStatus(ThunderheadStatus, StatusDurationForeverMs);
                SetElement(mutator, af: 1, ui: 0);
            }
        }
        else if (id == Manafont.CanonicalId)
        {
            mutator.ModifyMp((long)MaxMp);
            SetElement(mutator, af: elementCap, ui: 0);
            if (level >= BlizzardIVLevel)
                mutator.TryWriteCustomGaugeField(UmbralHeartsSlot, UmbralHeartCap);
            mutator.ApplyPlayerStatus(ThunderheadStatus, StatusDurationForeverMs);
            if (level >= ParadoxLevel)
                mutator.TryWriteCustomGaugeField(ParadoxSlot, 1);
        }
        else if (id == Amplifier.CanonicalId)
        {
            mutator.TryWriteCustomGaugeField(PolyglotSlot, Math.Min(maxPoly, poly + 1));
        }
        else if (id == Xenoglossy.CanonicalId || id == Foul.CanonicalId)
        {
            mutator.TryWriteCustomGaugeField(PolyglotSlot, Math.Max(0, poly - 1));
        }
        else if (IsThunderSpell(id))
        {
            RemoveOtherThunderDots(id, mutator);
        }

        if (Read(world, PolyglotSlot) > maxPoly)
            mutator.TryWriteCustomGaugeField(PolyglotSlot, maxPoly);
    }

    private static void SetElement(ISimulatedWorldMutator mutator, int af, int ui)
    {
        if (af > 0)
        {
            mutator.TryWriteCustomGaugeField(AstralFireSlot, af);
        }
        else if (ui > 0)
        {
            mutator.TryWriteCustomGaugeField(UmbralIceSlot, ui);
        }
        else
        {
            mutator.TryWriteCustomGaugeField(AstralFireSlot, 0);
            mutator.TryWriteCustomGaugeField(UmbralIceSlot, 0);
        }
    }

    private static void RemoveOtherThunderDots(uint actionId, ISimulatedWorldMutator mutator)
    {
        var applied = actionId switch
        {
            144 => ThunderStatus,
            7447 => ThunderIIStatus,
            153 => ThunderIIIStatus,
            7420 => ThunderIVStatus,
            36986 => HighThunderStatus,
            _ => HighThunderIIStatus
        };
        if (applied != ThunderStatus) mutator.RemoveTargetStatus(ThunderStatus);
        if (applied != ThunderIIStatus) mutator.RemoveTargetStatus(ThunderIIStatus);
        if (applied != ThunderIIIStatus) mutator.RemoveTargetStatus(ThunderIIIStatus);
        if (applied != ThunderIVStatus) mutator.RemoveTargetStatus(ThunderIVStatus);
        if (applied != HighThunderStatus) mutator.RemoveTargetStatus(HighThunderStatus);
        if (applied != HighThunderIIStatus) mutator.RemoveTargetStatus(HighThunderIIStatus);
    }

    private static bool IsFireSpell(uint id) => id is 141 or 147 or 152 or 162 or 3577 or 16505 or 25794 or 36989;
    private static bool IsIceSpell(uint id) => id is 142 or 154 or 159 or 3576 or 25793 or 25795;
    private static bool IsThunderSpell(uint id) => id is 144 or 7447 or 153 or 7420 or 36986 or 36987;

    private static bool HasBaseCastTime(uint id, byte level) => id switch
    {
        7422 => level < XenoglossyLevel,
        16505 => level < FlareStarLevel,
        141 or 142 or 147 or 152 or 154 or 159 or 162 or 3576 or 3577 or 25793 or 25794 or 25795 or 36989 => true,
        _ => false
    };

    private static uint RequiredMp(uint id, int af, int ui, int uh, bool hasFirestarter)
    {
        if (id == Fire.CanonicalId)
            return ui > 0 ? 0u : af > 0 && uh == 0 ? FireMpCost * 2 : FireMpCost;
        if (id == FireII.CanonicalId || id == HighFireII.CanonicalId)
            return ui > 0 ? 0u : af > 0 && uh == 0 ? FireIIMpCost * 2 : FireIIMpCost;
        if (id == FireIII.CanonicalId)
            return hasFirestarter || ui > 0 ? 0u : af > 0 ? (uh > 0 ? FireIIIMpCost : FireIIIMpCost * 2) : FireIIIMpCost;
        if (id == FireIV.CanonicalId)
            return uh > 0 ? FireIVMpCost : FireIVMpCost * 2;
        if (id == Flare.CanonicalId)
            return FlareMinMp;
        if (id == Despair.CanonicalId)
            return DespairMinMp;
        if (id == Scathe.CanonicalId)
            return ScatheMpCost;
        if (id == Paradox.CanonicalId)
            return af > 0 ? ParadoxAfMpCost : 0u;
        if (id == Blizzard.CanonicalId)
            return af > 0 || ui > 0 ? 0u : BlizzardMpCost;
        if (id == BlizzardII.CanonicalId)
            return af > 0 || ui > 0 ? 0u : BlizzardIIMpCost;
        if (id == HighBlizzardII.CanonicalId || id == BlizzardIII.CanonicalId)
            return af > 0 || ui > 0 ? 0u : BlizzardIIIMpCost;
        return 0u;
    }

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;
}
