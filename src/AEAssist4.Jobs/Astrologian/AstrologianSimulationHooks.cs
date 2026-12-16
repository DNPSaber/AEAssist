using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Astrologian.AstrologianActions;
using static AEAssist4.Jobs.Astrologian.AstrologianGaugeModel;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;

namespace AEAssist4.Jobs.Astrologian;

/// <summary>结算占星抽卡轮转（星极/灵极）、出卡 I/II/III、大小王冠卡、光速缩咏唱与地星成熟威力。</summary>
internal sealed class AstrologianSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint actionId, ISimulatedWorldView world)
    {
        if (actionId == PlayI.CanonicalId)
            return ReadCard(world, Card1Slot) is AstrologianCard.Balance or AstrologianCard.Spear;
        if (actionId == TheBalanceId)
            return ReadCard(world, Card1Slot) == AstrologianCard.Balance;
        if (actionId == TheSpearId)
            return ReadCard(world, Card1Slot) == AstrologianCard.Spear;
        if (actionId == PlayII.CanonicalId)
            return ReadCard(world, Card2Slot) is AstrologianCard.Arrow or AstrologianCard.Bole;
        if (actionId == TheArrowId)
            return ReadCard(world, Card2Slot) == AstrologianCard.Arrow;
        if (actionId == TheBoleId)
            return ReadCard(world, Card2Slot) == AstrologianCard.Bole;
        if (actionId == PlayIII.CanonicalId)
            return ReadCard(world, Card3Slot) is AstrologianCard.Spire or AstrologianCard.Ewer;
        if (actionId == TheSpireId)
            return ReadCard(world, Card3Slot) == AstrologianCard.Spire;
        if (actionId == TheEwerId)
            return ReadCard(world, Card3Slot) == AstrologianCard.Ewer;
        if (actionId == MinorArcana.CanonicalId)
            return ReadCard(world, CrownCardSlot) is AstrologianCard.Lord or AstrologianCard.Lady;
        if (actionId == LordOfCrownsId)
            return ReadCard(world, CrownCardSlot) == AstrologianCard.Lord;
        if (actionId == LadyOfCrownsId)
            return ReadCard(world, CrownCardSlot) == AstrologianCard.Lady;
        if (actionId == EarthlyStar.CanonicalId)
            return !world.HasPlayerStatus(EarthlyDominanceStatus) && !world.HasPlayerStatus(GiantDominanceStatus);
        return null;
    }

    public int? AdjustPotency(uint actionId, int basePotency, ISimulatedWorldView world)
    {
        if (actionId == MinorArcana.CanonicalId)
            return ReadCard(world, CrownCardSlot) == AstrologianCard.Lord ? 400 : 0;

        if (actionId == StellarDetonation.CanonicalId)
        {
            if (world.HasPlayerStatus(GiantDominanceStatus))
                return 310;
            if (world.HasPlayerStatus(EarthlyDominanceStatus))
                return world.PlayerStatusRemainingMs(EarthlyDominanceStatus) <= GiantDominanceDurationMs ? 310 : 205;
        }

        return null;
    }

    public long? AdjustCastMs(uint actionId, long castMs, ISimulatedWorldView world)
    {
        if (castMs <= 0 || !world.HasPlayerStatus(LightspeedStatus))
            return null;

        return Math.Max(0L, castMs - LightspeedCastReductionMs);
    }

    public void ApplyAfterAction(uint actionId, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        if (actionId == AstralDraw.CanonicalId || actionId == UmbralDrawId)
        {
            var isUmbral = actionId == UmbralDrawId
                || (world.TryReadCustomGaugeField(ActiveDrawSlot, out var rawDraw)
                    && rawDraw == (int)AstrologianDraw.Umbral);

            if (!isUmbral)
            {
                mutator.TryWriteCustomGaugeField(Card1Slot, (int)AstrologianCard.Balance);
                mutator.TryWriteCustomGaugeField(Card2Slot, (int)AstrologianCard.Arrow);
                mutator.TryWriteCustomGaugeField(Card3Slot, (int)AstrologianCard.Spire);
                mutator.TryWriteCustomGaugeField(CrownCardSlot,
                    world.PlayerLevel >= MinorArcanaLevel ? (int)AstrologianCard.Lord : (int)AstrologianCard.None);
                mutator.TryWriteCustomGaugeField(ActiveDrawSlot, (int)AstrologianDraw.Umbral);
            }
            else
            {
                mutator.TryWriteCustomGaugeField(Card1Slot, (int)AstrologianCard.Spear);
                mutator.TryWriteCustomGaugeField(Card2Slot, (int)AstrologianCard.Bole);
                mutator.TryWriteCustomGaugeField(Card3Slot, (int)AstrologianCard.Ewer);
                mutator.TryWriteCustomGaugeField(CrownCardSlot,
                    world.PlayerLevel >= MinorArcanaLevel ? (int)AstrologianCard.Lady : (int)AstrologianCard.None);
                mutator.TryWriteCustomGaugeField(ActiveDrawSlot, (int)AstrologianDraw.Astral);
            }
            return;
        }

        if (actionId == PlayI.CanonicalId)
        {
            var card = ReadCard(world, Card1Slot);
            var status = card == AstrologianCard.Spear ? SpearStatus : BalanceStatus;
            mutator.ApplyTargetStatus(status, CardDurationMs);
            mutator.TryWriteCustomGaugeField(Card1Slot, (int)AstrologianCard.None);
            return;
        }

        if (actionId is TheBalanceId or TheSpearId)
        {
            mutator.TryWriteCustomGaugeField(Card1Slot, (int)AstrologianCard.None);
            return;
        }

        if (actionId == PlayII.CanonicalId)
        {
            var card = ReadCard(world, Card2Slot);
            var status = card == AstrologianCard.Bole ? BoleStatus : ArrowStatus;
            mutator.ApplyTargetStatus(status, CardDurationMs);
            mutator.TryWriteCustomGaugeField(Card2Slot, (int)AstrologianCard.None);
            return;
        }

        if (actionId is TheArrowId or TheBoleId)
        {
            mutator.TryWriteCustomGaugeField(Card2Slot, (int)AstrologianCard.None);
            return;
        }

        if (actionId == PlayIII.CanonicalId)
        {
            var card = ReadCard(world, Card3Slot);
            var status = card == AstrologianCard.Ewer ? EwerStatus : SpireStatus;
            var duration = card == AstrologianCard.Ewer ? CardDurationMs : SpireDurationMs;
            mutator.ApplyTargetStatus(status, duration);
            mutator.TryWriteCustomGaugeField(Card3Slot, (int)AstrologianCard.None);
            return;
        }

        if (actionId is TheSpireId or TheEwerId)
        {
            mutator.TryWriteCustomGaugeField(Card3Slot, (int)AstrologianCard.None);
            return;
        }

        if (actionId == MinorArcana.CanonicalId || actionId is LordOfCrownsId or LadyOfCrownsId)
        {
            mutator.TryWriteCustomGaugeField(CrownCardSlot, (int)AstrologianCard.None);
            return;
        }

        if ((actionId == Helios.CanonicalId || actionId == AspectedHelios.CanonicalId || actionId == HeliosConjunctionId)
            && world.HasPlayerStatus(HoroscopeStatus))
        {
            mutator.RemovePlayerStatus(HoroscopeStatus);
            mutator.ApplyPlayerStatus(HoroscopeHeliosStatus, HoroscopeHeliosDurationMs);
        }
    }

    private static AstrologianCard ReadCard(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? (AstrologianCard)value : AstrologianCard.None;
}
