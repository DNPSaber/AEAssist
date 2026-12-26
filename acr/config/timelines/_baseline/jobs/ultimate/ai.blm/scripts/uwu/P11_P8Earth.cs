using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.BlackMage;

public sealed class P11_P8EarthScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-earth");

        plan.AllowBurstWindow("p8-earth", 0, 6782);

        plan.OnMechanic("p8-earth_11152_1", TimelineAnchor.Start, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 大地之怒 · 首轮昏乱（魔法）", "[D4] Earthen Fury - First P8 Roulette: Addle (Magical)")
            .Run(UseAddleOnFirstRoulettePrimal);
    }

    private static void UseAddleOnFirstRoulettePrimal(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetFlag("rouletteMitUsed"))
            return;

        ctx.SetFlag("rouletteMitUsed", true);
        ctx.InvokeCommand("mit.party.addle");
        ctx.LogInfo("P8 Primal Roulette (round 1): using Addle");
    }
}
